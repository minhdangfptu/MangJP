using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MangJP.Core.Services;

public sealed record AppUpdateInfo(
    string LatestVersion,
    string TagName,
    string ReleaseName,
    string ReleaseNotes,
    string HtmlUrl,
    string? InstallerDownloadUrl,
    long InstallerSizeBytes);

/// <summary>
/// Checks GitHub Releases for newer versions of MăngJP and downloads the latest installer.
/// </summary>
public static partial class AppUpdateService
{
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/minhdangfptu/MangJP/releases/latest";
    public const string ReleasesPageUrl = "https://github.com/minhdangfptu/MangJP/releases";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("MangJP-Updater/1.0 (https://github.com/minhdangfptu/MangJP)");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    [GeneratedRegex(@"(\d+)\.(\d+)(?:\.(\d+))?", RegexOptions.CultureInvariant)]
    private static partial Regex VersionRegex();

    public static Version? ParseVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var m = VersionRegex().Match(raw);
        if (!m.Success) return null;
        int major = int.Parse(m.Groups[1].Value);
        int minor = int.Parse(m.Groups[2].Value);
        int build = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
        return new Version(major, minor, build);
    }

    public static bool IsNewerVersion(string? currentVersion, string? remoteTag)
    {
        var cur = ParseVersion(currentVersion);
        var rem = ParseVersion(remoteTag);
        if (cur == null || rem == null) return false;
        return rem > cur;
    }

    public static AppUpdateInfo? ParseLatestReleaseJson(string json, string currentVersion)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? string.Empty : string.Empty;
            if (!IsNewerVersion(currentVersion, tag))
                return null;

            bool isDraft = root.TryGetProperty("draft", out var dEl) && dEl.ValueKind == JsonValueKind.True;
            bool isPre = root.TryGetProperty("prerelease", out var pEl) && pEl.ValueKind == JsonValueKind.True;
            if (isDraft || isPre)
                return null;

            var parsed = ParseVersion(tag)!;
            string latestVer = $"{parsed.Major}.{parsed.Minor}.{parsed.Build}";
            string name = root.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? tag : tag;
            string body = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? string.Empty : string.Empty;
            string htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? urlEl.GetString() ?? ReleasesPageUrl : ReleasesPageUrl;

            string? installerUrl = null;
            long installerSize = 0;
            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string assetName = asset.TryGetProperty("name", out var an) ? an.GetString() ?? string.Empty : string.Empty;
                    if (assetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        installerUrl = asset.TryGetProperty("browser_download_url", out var dl) ? dl.GetString() : null;
                        installerSize = asset.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var l) ? l : 0;
                        if (assetName.Contains("Installer", StringComparison.OrdinalIgnoreCase))
                            break;
                    }
                }
            }

            return new AppUpdateInfo(latestVer, tag, name, body.Trim(), htmlUrl, installerUrl, installerSize);
        }
        catch
        {
            return null;
        }
    }

    public static async Task<(bool Ok, AppUpdateInfo? Update, string? Error)> CheckForUpdateAsync(
        string currentVersion,
        CancellationToken ct = default)
    {
        try
        {
            using var resp = await Http.GetAsync(LatestReleaseApiUrl, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return (false, null, $"Không kiểm tra được phiên bản mới (HTTP {(int)resp.StatusCode}).");

            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var update = ParseLatestReleaseJson(json, currentVersion);
            return (true, update, null);
        }
        catch (TaskCanceledException)
        {
            return (false, null, "Hết thời gian kết nối tới GitHub.");
        }
        catch (Exception ex)
        {
            return (false, null, $"Không thể kết nối GitHub: {ex.Message}");
        }
    }

    public static async Task DownloadInstallerAsync(
        string downloadUrl,
        string destinationPath,
        IProgress<(long Downloaded, long Total)>? progress = null,
        CancellationToken ct = default)
    {
        using var dlClient = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        dlClient.DefaultRequestHeaders.UserAgent.ParseAdd("MangJP-Updater/1.0 (https://github.com/minhdangfptu/MangJP)");

        using var resp = await dlClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        long total = resp.Content.Headers.ContentLength ?? 0;
        string? dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        await using var source = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var target = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);

        byte[] buffer = new byte[81920];
        long downloaded = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            downloaded += read;
            progress?.Report((downloaded, total));
        }
    }
}
