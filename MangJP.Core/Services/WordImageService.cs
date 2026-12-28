using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MangJP.Core.Models;

namespace MangJP.Core.Services;

public sealed record ImageCandidate(string Title, string ThumbnailUrl, string SourceUrl);

public sealed class WordImageService
{
    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MangJP/1.12.6 (Japanese Learning Desktop App; https://github.com/minhdangfptu/MangJP)");
        return client;
    }

    public static string GetImagesDirectory()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MangJP",
            "images");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string SaveLocalImage(string sourceFilePath, string itemId)
    {
        if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
            throw new FileNotFoundException("Không tìm thấy file ảnh.", sourceFilePath);

        string ext = Path.GetExtension(sourceFilePath);
        if (string.IsNullOrWhiteSpace(ext)) ext = ".png";
        string safeId = string.IsNullOrWhiteSpace(itemId) ? Guid.NewGuid().ToString("N") : itemId;
        string destPath = Path.Combine(GetImagesDirectory(), $"{safeId}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}{ext.ToLowerInvariant()}");
        File.Copy(sourceFilePath, destPath, overwrite: true);
        return destPath;
    }

    /// <summary>
    /// Uses Gemini AI (if configured) to pick a concise visual English search phrase for a Japanese vocabulary card.
    /// Falls back cleanly to a local keyword if API key is missing or the call fails.
    /// </summary>
    public async Task<(string Keyword, AiTokenUsage? Usage)> SuggestSearchKeywordWithAiAsync(
        AppSettings settings,
        string term,
        string reading,
        string meaning,
        CancellationToken ct = default)
    {
        string fallback = BuildFallbackKeyword(term, meaning);
        if (string.IsNullOrWhiteSpace(settings.GeminiApiKey))
            return (fallback, null);

        string model = string.IsNullOrWhiteSpace(settings.GeminiModel)
            ? "gemini-3-flash-preview"
            : settings.GeminiModel.Trim();

        string endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent";
        string prompt =
            $"Give ONLY ONE short English noun phrase (1-3 words, no quotes, no explanation) to search for a clear photo illustrating this Japanese word:\n" +
            $"Word: {term}\nReading: {reading}\nVietnamese meaning: {meaning}";

        var payload = new JsonObject
        {
            ["contents"] = new JsonArray
            {
                new JsonObject
                {
                    ["parts"] = new JsonArray
                    {
                        new JsonObject { ["text"] = prompt }
                    }
                }
            },
            ["generationConfig"] = new JsonObject
            {
                ["temperature"] = 0.2,
                ["maxOutputTokens"] = 24
            }
        };

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
            };
            req.Headers.Add("x-goog-api-key", settings.GeminiApiKey.Trim());

            using var resp = await Http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
                return (fallback, null);

            string body = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            AiTokenUsage? usage = GeminiParserService.ExtractUsageMetadata(doc);

            string? text = null;
            if (doc.RootElement.TryGetProperty("candidates", out var cands) && cands.GetArrayLength() > 0)
            {
                var parts = cands[0].GetProperty("content").GetProperty("parts");
                foreach (var p in parts.EnumerateArray())
                {
                    if (p.TryGetProperty("thought", out var th) && th.ValueKind == JsonValueKind.True)
                        continue;
                    if (p.TryGetProperty("text", out var t))
                    {
                        text = t.GetString();
                        break;
                    }
                }
            }

            string clean = (text ?? string.Empty).Trim().Trim('"', '\'', '.', '\n', '\r');
            return (string.IsNullOrWhiteSpace(clean) ? fallback : clean, usage);
        }
        catch
        {
            return (fallback, null);
        }
    }

    public static string BuildFallbackKeyword(string term, string meaning)
    {
        if (!string.IsNullOrWhiteSpace(meaning))
        {
            var first = meaning.Split([',', ';', '/', '(', '（'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault()?.Trim();
            if (!string.IsNullOrWhiteSpace(first))
                return first;
        }
        return (term ?? string.Empty).Trim();
    }

    /// <summary>
    /// Searches public Wikipedia/Wikimedia Commons thumbnail images (free, no API key required).
    /// Tries English Wikipedia -> Japanese Wikipedia -> Wikimedia Commons.
    /// </summary>
    public async Task<List<ImageCandidate>> SearchWebImagesAsync(
        string query,
        string? fallbackJapaneseTerm = null,
        int limit = 8,
        CancellationToken ct = default)
    {
        var results = new List<ImageCandidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Merge(IEnumerable<ImageCandidate> items)
        {
            foreach (var item in items)
            {
                if (results.Count >= limit) break;
                if (string.IsNullOrWhiteSpace(item.ThumbnailUrl)) continue;
                if (item.ThumbnailUrl.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) continue;
                if (seen.Add(item.ThumbnailUrl))
                    results.Add(item);
            }
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            Merge(await QueryWikipediaImagesAsync("en.wikipedia.org", query.Trim(), limit, ct));
            if (results.Count < limit)
                Merge(await QueryCommonsImagesAsync(query.Trim(), limit - results.Count, ct));
        }

        if (results.Count < limit && !string.IsNullOrWhiteSpace(fallbackJapaneseTerm))
        {
            Merge(await QueryWikipediaImagesAsync("ja.wikipedia.org", fallbackJapaneseTerm.Trim(), limit - results.Count, ct));
        }

        return results;
    }

    private static async Task<List<ImageCandidate>> QueryWikipediaImagesAsync(string host, string query, int limit, CancellationToken ct)
    {
        var list = new List<ImageCandidate>();
        string url =
            $"https://{host}/w/api.php?action=query&generator=search&gsrsearch={Uri.EscapeDataString(query)}" +
            $"&gsrlimit={Math.Clamp(limit * 2, 6, 20)}&prop=pageimages|info&inprop=url&piprop=thumbnail&pithumbsize=500&format=json&origin=*";
        try
        {
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return list;

            string json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("query", out var q) || !q.TryGetProperty("pages", out var pages))
                return list;

            foreach (var prop in pages.EnumerateObject())
            {
                var p = prop.Value;
                if (!p.TryGetProperty("thumbnail", out var thumb) || !thumb.TryGetProperty("source", out var src))
                    continue;

                string thumbUrl = src.GetString() ?? string.Empty;
                string title = p.TryGetProperty("title", out var t) ? t.GetString() ?? query : query;
                string fullUrl = p.TryGetProperty("fullurl", out var u) ? u.GetString() ?? thumbUrl : thumbUrl;
                if (!string.IsNullOrWhiteSpace(thumbUrl))
                    list.Add(new ImageCandidate(title, thumbUrl, fullUrl));
            }
        }
        catch
        {
            // Ignore network errors cleanly
        }
        return list;
    }

    private static async Task<List<ImageCandidate>> QueryCommonsImagesAsync(string query, int limit, CancellationToken ct)
    {
        var list = new List<ImageCandidate>();
        string url =
            $"https://commons.wikimedia.org/w/api.php?action=query&generator=search&gsrnamespace=6" +
            $"&gsrsearch={Uri.EscapeDataString(query)}&gsrlimit={Math.Clamp(limit * 2, 6, 16)}" +
            $"&prop=imageinfo&iiprop=url|mime&iiurlwidth=500&format=json&origin=*";
        try
        {
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return list;

            string json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("query", out var q) || !q.TryGetProperty("pages", out var pages))
                return list;

            foreach (var prop in pages.EnumerateObject())
            {
                var p = prop.Value;
                if (!p.TryGetProperty("imageinfo", out var ii) || ii.GetArrayLength() == 0)
                    continue;
                var info = ii[0];
                string mime = info.TryGetProperty("mime", out var m) ? m.GetString() ?? string.Empty : string.Empty;
                if (!mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase) || mime.Contains("svg", StringComparison.OrdinalIgnoreCase))
                    continue;

                string thumbUrl = info.TryGetProperty("thumburl", out var tu)
                    ? tu.GetString() ?? string.Empty
                    : (info.TryGetProperty("url", out var rawU) ? rawU.GetString() ?? string.Empty : string.Empty);
                string title = (p.TryGetProperty("title", out var t) ? t.GetString() ?? query : query).Replace("File:", "");
                string descUrl = info.TryGetProperty("descriptionurl", out var du) ? du.GetString() ?? thumbUrl : thumbUrl;

                if (!string.IsNullOrWhiteSpace(thumbUrl))
                    list.Add(new ImageCandidate(title, thumbUrl, descUrl));
            }
        }
        catch
        {
            // Ignore network errors cleanly
        }
        return list;
    }
}
