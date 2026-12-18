using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MangJP.Core.Models;
using MongoDB.Driver;

namespace MangJP.Core.Services;

public sealed record AuthResult(bool Success, string Message, UserAccount? User = null);

public sealed class AuthService
{
    public const string BuiltInAdminUsername = "admin";
    private const string BuiltInAdminPassword = "Support@jpmd";

    private readonly DatabaseStore _store;
    private readonly string _usersPath;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public AuthService(DatabaseStore store)
    {
        _store = store;
        string baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MangJP");
        Directory.CreateDirectory(baseDir);
        _usersPath = Path.Combine(baseDir, "users.json");
    }

    public AuthResult Register(string username, string fullName, string email, string password)
    {
        string cleanUser = username.Trim().ToLowerInvariant();
        string cleanName = fullName.Trim();
        string cleanEmail = email.Trim().ToLowerInvariant();

        if (cleanUser == BuiltInAdminUsername)
            return new AuthResult(false, "Tên đăng nhập 'admin' được dành riêng cho tài khoản quản trị hệ thống.");
        if (cleanUser.Length < 3 || cleanUser.Contains(' '))
            return new AuthResult(false, "Tên đăng nhập phải từ 3 ký tự trở lên và không chứa khoảng trắng.");
        if (string.IsNullOrWhiteSpace(cleanName))
            return new AuthResult(false, "Vui lòng nhập tên đầy đủ.");
        if (!cleanEmail.Contains('@') || !cleanEmail.Contains('.'))
            return new AuthResult(false, "Email không hợp lệ.");
        if (password.Length < 6)
            return new AuthResult(false, "Mật khẩu phải từ 6 ký tự trở lên.");

        var settings = _store.LoadSettings();
        var users = LoadLocalUsers();

        // Check MongoDB if configured
        IMongoCollection<UserAccount>? mongoCol = null;
        try
        {
            var db = _store.TryGetMongoDatabase(settings);
            if (db != null)
            {
                mongoCol = db.GetCollection<UserAccount>("users");
                var exists = mongoCol.Find(u => u.Username == cleanUser || u.Email == cleanEmail).FirstOrDefault();
                if (exists != null)
                    return new AuthResult(false, "Tên đăng nhập hoặc email đã được sử dụng.");
            }
        }
        catch { /* fallback to local */ }

        if (users.Any(u => u.Username == cleanUser || u.Email == cleanEmail))
            return new AuthResult(false, "Tên đăng nhập hoặc email đã tồn tại.");

        var account = new UserAccount
        {
            Username = cleanUser,
            FullName = cleanName,
            Email = cleanEmail,
            PasswordHash = HashPassword(password),
            CreatedAt = DateTime.UtcNow
        };

        try
        {
            mongoCol?.InsertOne(account);
        }
        catch { /* keep local copy */ }

        users.Add(account);
        SaveLocalUsers(users);
        ApplySession(settings, account);
        return new AuthResult(true, $"Chào mừng {account.FullName}!", account);
    }

    public AuthResult Login(string usernameOrEmail, string password)
    {
        string key = usernameOrEmail.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrEmpty(password))
            return new AuthResult(false, "Vui lòng nhập tên đăng nhập/email và mật khẩu.");

        var settings = _store.LoadSettings();

        if (string.Equals(key, BuiltInAdminUsername, StringComparison.OrdinalIgnoreCase))
        {
            if (!VerifyBuiltInAdmin(key, password))
                return new AuthResult(false, "Mật khẩu quản trị không chính xác.");

            var adminAcc = CreateBuiltInAdminAccount();
            ApplySession(settings, adminAcc);
            return new AuthResult(true, "Đăng nhập Quản trị viên thành công!", adminAcc);
        }

        UserAccount? found = null;

        try
        {
            var db = _store.TryGetMongoDatabase(settings);
            if (db != null)
            {
                var col = db.GetCollection<UserAccount>("users");
                found = col.Find(u => u.Username == key || u.Email == key).FirstOrDefault();
            }
        }
        catch { /* fallback to local */ }

        found ??= LoadLocalUsers().FirstOrDefault(u => u.Username == key || u.Email == key);
        if (found == null)
            return new AuthResult(false, "Tài khoản không tồn tại.");

        if (!VerifyPassword(password, found.PasswordHash))
            return new AuthResult(false, "Mật khẩu không chính xác.");

        ApplySession(settings, found);
        return new AuthResult(true, $"Đăng nhập thành công! Xin chào {found.FullName}.", found);
    }

    public void Logout()
    {
        var settings = _store.LoadSettings();
        settings.CurrentUserId = string.Empty;
        settings.CurrentUsername = string.Empty;
        settings.CurrentFullName = string.Empty;
        settings.CurrentEmail = string.Empty;
        settings.AuthSkippedAsGuest = false;
        _store.SaveSettings(settings);
    }

    public void ContinueAsGuest()
    {
        var settings = _store.LoadSettings();
        settings.AuthSkippedAsGuest = true;
        _store.SaveSettings(settings);
    }

    public async Task<AuthResult> RequestPasswordResetAsync(string email)
    {
        string cleanEmail = email.Trim().ToLowerInvariant();
        if (!cleanEmail.Contains('@') || !cleanEmail.Contains('.'))
            return new AuthResult(false, "Vui lòng nhập email hợp lệ.");

        var settings = _store.LoadSettings();
        bool hasSmtp = !string.IsNullOrWhiteSpace(settings.SmtpEmail) && !string.IsNullOrWhiteSpace(settings.SmtpAppPassword);
        bool hasResend = !string.IsNullOrWhiteSpace(settings.ResendApiKey);
        if (!hasSmtp && !hasResend)
            return new AuthResult(false, "Chưa cấu hình Gmail SMTP hoặc Resend API Key trong Cài đặt → Hệ thống.");

        var users = LoadLocalUsers();
        UserAccount? found = null;
        IMongoCollection<UserAccount>? mongoCol = null;
        try
        {
            var db = _store.TryGetMongoDatabase(settings);
            if (db != null)
            {
                mongoCol = db.GetCollection<UserAccount>("users");
                found = mongoCol.Find(u => u.Email == cleanEmail).FirstOrDefault();
            }
        }
        catch { }

        found ??= users.FirstOrDefault(u => u.Email == cleanEmail);
        if (found == null)
            return new AuthResult(false, "Không tìm thấy tài khoản nào với email này.");

        string otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        found.ResetOtpHash = HashPassword(otp);
        found.ResetOtpExpiryUtc = DateTime.UtcNow.AddMinutes(10);

        try
        {
            mongoCol?.ReplaceOne(u => u.Id == found.Id, found, new ReplaceOptions { IsUpsert = true });
        }
        catch { }

        var idx = users.FindIndex(u => u.Id == found.Id || u.Email == cleanEmail);
        if (idx >= 0) users[idx] = found; else users.Add(found);
        SaveLocalUsers(users);

        string subject = "MăngJP — Mã xác nhận đặt lại mật khẩu";
        string html = $"<div style='font-family:sans-serif;padding:16px'><h2>MăngJP — Đặt lại mật khẩu</h2><p>Xin chào <b>{WebUtility.HtmlEncode(found.FullName)}</b>,</p><p>Mã OTP của bạn là:</p><div style='font-size:28px;font-weight:bold;letter-spacing:6px;color:#E11D48;margin:12px 0'>{otp}</div><p>Mã có hiệu lực trong <b>10 phút</b>.</p></div>";

        try
        {
            if (hasSmtp)
            {
                using var msg = new MailMessage(settings.SmtpEmail.Trim(), cleanEmail, subject, html) { IsBodyHtml = true };
                using var smtp = new SmtpClient("smtp.gmail.com", 587)
                {
                    EnableSsl = true,
                    Credentials = new NetworkCredential(settings.SmtpEmail.Trim(), settings.SmtpAppPassword.Replace(" ", ""))
                };
                await smtp.SendMailAsync(msg);
                return new AuthResult(true, $"Đã gửi mã OTP 6 số tới {cleanEmail} qua Gmail!");
            }
            else
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                http.DefaultRequestHeaders.Add("Authorization", $"Bearer {settings.ResendApiKey.Trim()}");
                var body = JsonSerializer.Serialize(new
                {
                    from = string.IsNullOrWhiteSpace(settings.ResendFromEmail) ? "MangJP <onboarding@resend.dev>" : settings.ResendFromEmail.Trim(),
                    to = new[] { cleanEmail },
                    subject,
                    html
                });
                using var content = new StringContent(body, Encoding.UTF8, "application/json");
                using var resp = await http.PostAsync("https://api.resend.com/emails", content);
                if (!resp.IsSuccessStatusCode)
                {
                    string err = await resp.Content.ReadAsStringAsync();
                    return new AuthResult(false, $"Resend lỗi ({(int)resp.StatusCode}): {err}");
                }
                return new AuthResult(true, $"Đã gửi mã OTP 6 số tới {cleanEmail} qua Resend!");
            }
        }
        catch (Exception ex)
        {
            return new AuthResult(false, $"Gửi email thất bại: {ex.Message}");
        }
    }

    public AuthResult ResetPasswordWithOtp(string email, string otp, string newPassword)
    {
        string cleanEmail = email.Trim().ToLowerInvariant();
        string cleanOtp = otp.Trim();
        if (cleanOtp.Length != 6)
            return new AuthResult(false, "Mã OTP phải gồm 6 chữ số.");
        if (newPassword.Length < 6)
            return new AuthResult(false, "Mật khẩu mới phải từ 6 ký tự trở lên.");

        var settings = _store.LoadSettings();
        var users = LoadLocalUsers();
        UserAccount? found = null;
        IMongoCollection<UserAccount>? mongoCol = null;

        try
        {
            var db = _store.TryGetMongoDatabase(settings);
            if (db != null)
            {
                mongoCol = db.GetCollection<UserAccount>("users");
                found = mongoCol.Find(u => u.Email == cleanEmail).FirstOrDefault();
            }
        }
        catch { }

        found ??= users.FirstOrDefault(u => u.Email == cleanEmail);
        if (found == null)
            return new AuthResult(false, "Không tìm thấy tài khoản.");
        if (found.ResetOtpExpiryUtc == null || found.ResetOtpExpiryUtc < DateTime.UtcNow)
            return new AuthResult(false, "Mã OTP đã hết hạn hoặc chưa được yêu cầu.");
        if (!VerifyPassword(cleanOtp, found.ResetOtpHash))
            return new AuthResult(false, "Mã OTP không chính xác.");

        found.PasswordHash = HashPassword(newPassword);
        found.ResetOtpHash = string.Empty;
        found.ResetOtpExpiryUtc = null;

        try
        {
            mongoCol?.ReplaceOne(u => u.Id == found.Id, found, new ReplaceOptions { IsUpsert = true });
        }
        catch { }

        var idx = users.FindIndex(u => u.Id == found.Id || u.Email == cleanEmail);
        if (idx >= 0) users[idx] = found; else users.Add(found);
        SaveLocalUsers(users);
        return new AuthResult(true, "Đặt lại mật khẩu thành công! Bạn có thể đăng nhập ngay.");
    }

    private void ApplySession(AppSettings settings, UserAccount user)
    {
        settings.CurrentUserId = user.Id;
        settings.CurrentUsername = user.Username;
        settings.CurrentFullName = user.FullName;
        settings.CurrentEmail = user.Email;
        settings.AuthSkippedAsGuest = false;
        _store.SaveSettings(settings);
    }

    private List<UserAccount> LoadLocalUsers()
    {
        if (!File.Exists(_usersPath)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<UserAccount>>(File.ReadAllText(_usersPath), JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private void SaveLocalUsers(List<UserAccount> users)
    {
        File.WriteAllText(_usersPath, JsonSerializer.Serialize(users, JsonOptions));
    }

    public static string HashPassword(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = SHA256.HashData([.. salt, .. Encoding.UTF8.GetBytes(password)]);
        return $"{Convert.ToHexString(salt)}:{Convert.ToHexString(hash)}";
    }

    public static bool VerifyBuiltInAdmin(string username, string password)
    {
        if (!string.Equals(username?.Trim(), BuiltInAdminUsername, StringComparison.OrdinalIgnoreCase))
            return false;
        byte[] actual = Encoding.UTF8.GetBytes(password ?? string.Empty);
        byte[] expected = Encoding.UTF8.GetBytes(BuiltInAdminPassword);
        return actual.Length == expected.Length && CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    public static UserAccount CreateBuiltInAdminAccount() => new()
    {
        Id = "admin-system",
        Username = BuiltInAdminUsername,
        FullName = "Quản trị viên Hệ thống",
        Email = "admin@mangjp.local",
        Role = "Admin"
    };

    public static bool VerifyPassword(string password, string stored)
    {
        var parts = stored.Split(':');
        if (parts.Length != 2) return false;
        try
        {
            byte[] salt = Convert.FromHexString(parts[0]);
            byte[] expected = Convert.FromHexString(parts[1]);
            byte[] actual = SHA256.HashData([.. salt, .. Encoding.UTF8.GetBytes(password)]);
            return CryptographicOperations.FixedTimeEquals(expected, actual);
        }
        catch
        {
            return false;
        }
    }
}
