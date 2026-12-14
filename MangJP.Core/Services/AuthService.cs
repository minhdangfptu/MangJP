using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MangJP.Core.Models;
using MongoDB.Driver;

namespace MangJP.Core.Services;

public sealed record AuthResult(bool Success, string Message, UserAccount? User = null);

public sealed class AuthService
{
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
