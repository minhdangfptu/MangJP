using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MangJP.Core.Models;

namespace MangJP.Core.Services;

public sealed record CalendarSyncResult(bool Success, string Message, string? EventId = null);

public sealed class GoogleCalendarService
{
    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(25) };
    private const string Scope = "https://www.googleapis.com/auth/calendar.events";

    public static bool IsConnected(AppSettings settings) =>
        !string.IsNullOrWhiteSpace(settings.GoogleAccessToken)
        || !string.IsNullOrWhiteSpace(settings.GoogleRefreshToken);

    public async Task<(bool Success, string Message)> AuthorizeWithBrowserAsync(
        AppSettings settings,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(settings.GoogleClientId))
        {
            return (false, "Vui lòng nhập Google OAuth Client ID trong Cài đặt trước khi kết nối.");
        }

        int port = GetRandomUnusedPort();
        string redirectUri = $"http://127.0.0.1:{port}/";
        string codeVerifier = GenerateCodeVerifier();
        string codeChallenge = ComputeCodeChallenge(codeVerifier);
        string state = Guid.NewGuid().ToString("N");

        string authUrl =
            "https://accounts.google.com/o/oauth2/v2/auth" +
            $"?client_id={Uri.EscapeDataString(settings.GoogleClientId.Trim())}" +
            $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
            "&response_type=code" +
            $"&scope={Uri.EscapeDataString(Scope)}" +
            $"&state={state}" +
            $"&code_challenge={codeChallenge}" +
            "&code_challenge_method=S256" +
            "&access_type=offline" +
            "&prompt=consent";

        using var listener = new HttpListener();
        listener.Prefixes.Add(redirectUri);
        listener.Start();

        Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });

        var contextTask = listener.GetContextAsync();
        using var reg = ct.Register(() => listener.Stop());
        var context = await contextTask;

        string? code = context.Request.QueryString["code"];
        string? returnedState = context.Request.QueryString["state"];
        string? error = context.Request.QueryString["error"];

        string html = string.IsNullOrEmpty(error)
            ? "<html><body style='font-family:Segoe UI;text-align:center;padding:40px'><h2>✅ Kết nối Google Calendar thành công!</h2><p>Bạn có thể đóng tab này và quay lại MăngJP.</p></body></html>"
            : $"<html><body style='font-family:Segoe UI;text-align:center;padding:40px'><h2>❌ Kết nối thất bại: {WebUtility.HtmlEncode(error)}</h2></body></html>";

        byte[] buffer = Encoding.UTF8.GetBytes(html);
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.ContentLength64 = buffer.Length;
        await context.Response.OutputStream.WriteAsync(buffer, ct);
        context.Response.Close();

        if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code) || returnedState != state)
        {
            return (false, $"Xác thực Google không thành công: {error ?? "Thiếu mã xác thực"}");
        }

        return await ExchangeCodeForTokenAsync(settings, code, redirectUri, codeVerifier, ct);
    }

    private static async Task<(bool Success, string Message)> ExchangeCodeForTokenAsync(
        AppSettings settings,
        string code,
        string redirectUri,
        string codeVerifier,
        CancellationToken ct)
    {
        var form = new Dictionary<string, string>
        {
            ["client_id"] = settings.GoogleClientId.Trim(),
            ["code"] = code,
            ["code_verifier"] = codeVerifier,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = redirectUri
        };
        if (!string.IsNullOrWhiteSpace(settings.GoogleClientSecret))
            form["client_secret"] = settings.GoogleClientSecret.Trim();

        using var resp = await SharedHttp.PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(form), ct);
        string body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            return (false, $"Lỗi lấy token Google ({(int)resp.StatusCode}): {body}");

        using var doc = JsonDocument.Parse(body);
        settings.GoogleAccessToken = doc.RootElement.GetProperty("access_token").GetString() ?? string.Empty;
        if (doc.RootElement.TryGetProperty("refresh_token", out var rt))
            settings.GoogleRefreshToken = rt.GetString() ?? settings.GoogleRefreshToken;
        int expiresIn = doc.RootElement.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 3600;
        settings.GoogleTokenExpiry = DateTime.UtcNow.AddSeconds(expiresIn - 60);

        return (true, "Đã kết nối Google Calendar thành công!");
    }

    public async Task<bool> EnsureValidAccessTokenAsync(AppSettings settings, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(settings.GoogleAccessToken)
            && (!settings.GoogleTokenExpiry.HasValue || settings.GoogleTokenExpiry.Value > DateTime.UtcNow))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(settings.GoogleRefreshToken) || string.IsNullOrWhiteSpace(settings.GoogleClientId))
            return !string.IsNullOrWhiteSpace(settings.GoogleAccessToken);

        var form = new Dictionary<string, string>
        {
            ["client_id"] = settings.GoogleClientId.Trim(),
            ["refresh_token"] = settings.GoogleRefreshToken.Trim(),
            ["grant_type"] = "refresh_token"
        };
        if (!string.IsNullOrWhiteSpace(settings.GoogleClientSecret))
            form["client_secret"] = settings.GoogleClientSecret.Trim();

        try
        {
            using var resp = await SharedHttp.PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(form), ct);
            if (!resp.IsSuccessStatusCode) return false;

            string body = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            settings.GoogleAccessToken = doc.RootElement.GetProperty("access_token").GetString() ?? string.Empty;
            int expiresIn = doc.RootElement.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 3600;
            settings.GoogleTokenExpiry = DateTime.UtcNow.AddSeconds(expiresIn - 60);
            return !string.IsNullOrWhiteSpace(settings.GoogleAccessToken);
        }
        catch
        {
            return false;
        }
    }

    public async Task<CalendarSyncResult> UpsertLessonEventAsync(
        AppSettings settings,
        LessonNote note,
        CancellationToken ct = default)
    {
        if (!await EnsureValidAccessTokenAsync(settings, ct))
            return new CalendarSyncResult(false, "Chưa kết nối hoặc token Google Calendar đã hết hạn.");

        string calendarId = string.IsNullOrWhiteSpace(settings.GoogleCalendarId) ? "primary" : settings.GoogleCalendarId.Trim();
        var (startDt, endDt) = ParseStudyTimeRange(note.StudyDate, note.StudyTime);
        int reminderMinutes = Math.Clamp(settings.GoogleReminderMinutes, 5, 10080);

        var descSb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(note.PreparationMaterials))
            descSb.AppendLine($"📚 Tài liệu chuẩn bị: {note.PreparationMaterials}");
        if (!string.IsNullOrWhiteSpace(note.Homework))
            descSb.AppendLine($"📝 Bài tập về nhà: {note.Homework}");
        if (!string.IsNullOrWhiteSpace(note.NextSessionPlan))
            descSb.AppendLine($"📅 Buổi sau: {note.NextSessionPlan}");

        string[] links = new[] { note.YoutubeLink1, note.YoutubeLink2, note.YoutubeLink3 }
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToArray();
        if (links.Length > 0)
            descSb.AppendLine("🔗 Link hỗ trợ:\n" + string.Join("\n", links));

        var payload = new
        {
            summary = string.IsNullOrWhiteSpace(note.Title) ? "Buổi học tiếng Nhật (MăngJP)" : note.Title.Trim(),
            description = descSb.ToString().Trim(),
            start = new
            {
                dateTime = startDt.ToString("yyyy-MM-ddTHH:mm:ss"),
                timeZone = "Asia/Ho_Chi_Minh"
            },
            end = new
            {
                dateTime = endDt.ToString("yyyy-MM-ddTHH:mm:ss"),
                timeZone = "Asia/Ho_Chi_Minh"
            },
            reminders = new
            {
                useDefault = false,
                overrides = new[]
                {
                    new { method = "popup", minutes = reminderMinutes }
                }
            }
        };

        string json = JsonSerializer.Serialize(payload);
        bool isUpdate = !string.IsNullOrWhiteSpace(note.GoogleEventId);
        string url = isUpdate
            ? $"https://www.googleapis.com/calendar/v3/calendars/{Uri.EscapeDataString(calendarId)}/events/{Uri.EscapeDataString(note.GoogleEventId)}"
            : $"https://www.googleapis.com/calendar/v3/calendars/{Uri.EscapeDataString(calendarId)}/events";

        using var req = new HttpRequestMessage(isUpdate ? HttpMethod.Put : HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.GoogleAccessToken);
        req.Content = new StringContent(json, Encoding.UTF8, "application/json");

        try
        {
            using var resp = await SharedHttp.SendAsync(req, ct);
            string respText = await resp.Content.ReadAsStringAsync(ct);

            if (!resp.IsSuccessStatusCode)
            {
                // If event was deleted on Google side, retry as POST
                if (isUpdate && (int)resp.StatusCode == 404)
                {
                    note.GoogleEventId = string.Empty;
                    return await UpsertLessonEventAsync(settings, note, ct);
                }
                return new CalendarSyncResult(false, $"Google Calendar lỗi ({(int)resp.StatusCode}): {respText}");
            }

            using var doc = JsonDocument.Parse(respText);
            string? eventId = doc.RootElement.TryGetProperty("id", out var idProp) ? idProp.GetString() : note.GoogleEventId;
            return new CalendarSyncResult(true, $"Đã đồng bộ Google Calendar (nhắc trước {reminderMinutes} phút)!", eventId);
        }
        catch (Exception ex)
        {
            return new CalendarSyncResult(false, $"Lỗi đồng bộ Google Calendar: {ex.Message}");
        }
    }

    public static (DateTime Start, DateTime End) ParseStudyTimeRange(DateTime studyDate, string? studyTime)
    {
        DateTime day = studyDate.Date;
        if (string.IsNullOrWhiteSpace(studyTime))
            return (day.AddHours(19), day.AddHours(20).AddMinutes(30));

        string[] parts = studyTime.Split(['-', '–', '~'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 1 && TimeSpan.TryParse(parts[0], out var startTs))
        {
            DateTime start = day.Add(startTs);
            if (parts.Length >= 2 && TimeSpan.TryParse(parts[1], out var endTs) && endTs > startTs)
                return (start, day.Add(endTs));

            return (start, start.AddMinutes(90));
        }

        return (day.AddHours(19), day.AddHours(20).AddMinutes(30));
    }

    private static int GetRandomUnusedPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static string GenerateCodeVerifier()
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static string ComputeCodeChallenge(string verifier)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(verifier));
        return Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
