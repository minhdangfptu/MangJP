using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MangJP.Core.Models;

namespace MangJP.Core.Services;

public sealed record ImageCandidate(string Title, string ThumbnailUrl, string SourceUrl);

public sealed class WordImageService
{
    private static readonly HttpClient Http = CreateHttpClient();

    private static readonly string[] ExcludedTitleTerms =
    [
        "actor", "actress", "singer", "rapper", "model", "footballer", "politician",
        "player", "album", "discography", "film", "movie", "episode", "series",
        "portrait", "photo", "flag", "coat of arms", "map of", "logo", "signature",
        "finger-print", "fingerprint", "guide to", "textbook scan", "coat_of_arms", "@2x"
    ];

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MangJP/1.12.11 (Japanese Learning Desktop App; https://github.com/minhdangfptu/MangJP)");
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
    /// Uses Gemini AI to generate a concrete English illustration search phrase in the style of
    /// Japanese textbooks (Nihongo Soumatome / Irasutoya). Never returns Vietnamese text.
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
            ? "gemini-2.5-flash"
            : settings.GeminiModel.Trim();

        string endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent";
        string prompt =
            $"For a Japanese textbook flashcard (style: Nihongo Soumatome simple illustration / clipart), " +
            $"give ONLY a short English search phrase (2-4 words) for finding a clean cute illustration (NOT a celebrity or photo of a real person).\n" +
            $"Japanese: {term}\nReading: {reading}\nVietnamese meaning: {meaning}\n" +
            $"Example output: cute puppy illustration";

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
                ["maxOutputTokens"] = 128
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
            // Avoid returning multi-sentence text
            if (clean.Length > 55) clean = clean.Split('\n', '.', ',')[0].Trim();
            return (string.IsNullOrWhiteSpace(clean) ? fallback : clean, usage);
        }
        catch
        {
            return (fallback, null);
        }
    }

    public static string BuildFallbackKeyword(string term, string meaning)
    {
        // Default search query: Soumatome-style Japanese illustration (zero AI tokens used)
        string jp = (term ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(jp))
            return $"{jp} soumatome";
        return (meaning ?? string.Empty).Trim();
    }

    public static string BuildGoogleSoumatomeSearchUrl(string term, string? searchBoxText = null)
    {
        string raw = (searchBoxText ?? string.Empty).Trim();
        string q;
        if (!string.IsNullOrWhiteSpace(raw))
        {
            q = raw.Contains("soumatome", StringComparison.OrdinalIgnoreCase) || raw.Contains("イラスト", StringComparison.Ordinal)
                ? raw
                : $"{raw} soumatome イラスト";
        }
        else
        {
            q = $"{(term ?? string.Empty).Trim()} soumatome イラスト";
        }
        return $"https://www.google.com/search?tbm=isch&q={Uri.EscapeDataString(q)}";
    }

    /// <summary>
    /// Searches Wikimedia Commons illustrations/drawings/clipart first (Soumatome textbook style),
    /// then falls back to Japanese Wikipedia / English Wikipedia while filtering out people/celebrity photos.
    /// </summary>
    public async Task<List<ImageCandidate>> SearchWebImagesAsync(
        string query,
        string? fallbackJapaneseTerm = null,
        int limit = 8,
        string? googleApiKey = null,
        string? googleSearchEngineId = null,
        string? pixabayApiKey = null,
        CancellationToken ct = default)
    {
        var results = new List<ImageCandidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Merge(IEnumerable<ImageCandidate> items, bool skipTitleFilter = false)
        {
            foreach (var item in items)
            {
                if (results.Count >= limit) break;
                if (string.IsNullOrWhiteSpace(item.ThumbnailUrl)) continue;
                if (item.ThumbnailUrl.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) continue;
                if (!skipTitleFilter && IsLikelyIrrelevantTitle(item.Title)) continue;
                if (seen.Add(item.ThumbnailUrl))
                    results.Add(item);
            }
        }

        string q = (query ?? string.Empty).Trim();
        string cleanApiQuery = System.Text.RegularExpressions.Regex
            .Replace(q, @"\b(soumatome|総まとめ)\b", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            .Trim();
        if (string.IsNullOrWhiteSpace(cleanApiQuery))
            cleanApiQuery = (fallbackJapaneseTerm ?? string.Empty).Trim();

        // 1. Pixabay API (preferred free illustration API — Soumatome textbook style!)
        if (!string.IsNullOrWhiteSpace(pixabayApiKey) && !string.IsNullOrWhiteSpace(cleanApiQuery))
        {
            var illusTask = QueryPixabayImagesAsync(pixabayApiKey.Trim(), cleanApiQuery, "illustration", limit, ct);
            var vecTask = QueryPixabayImagesAsync(pixabayApiKey.Trim(), cleanApiQuery, "vector", limit, ct);
            var batchesPix = await Task.WhenAll(illusTask, vecTask);
            Merge(batchesPix[0], skipTitleFilter: true);
            Merge(batchesPix[1], skipTitleFilter: true);
            if (results.Count < 4)
            {
                var allHits = await QueryPixabayImagesAsync(pixabayApiKey.Trim(), cleanApiQuery, "all", limit - results.Count, ct);
                Merge(allHits, skipTitleFilter: true);
            }
            if (results.Count > 0)
                return results;
        }

        // 2. Optional Google Custom Search JSON API (if project has access)
        if (!string.IsNullOrWhiteSpace(googleApiKey) && !string.IsNullOrWhiteSpace(googleSearchEngineId) && !string.IsNullOrWhiteSpace(q))
        {
            var gItems = await QueryGoogleCustomSearchImagesAsync(googleApiKey.Trim(), googleSearchEngineId.Trim(), q, limit, ct);
            Merge(gItems, skipTitleFilter: true);
            if (results.Count > 0)
                return results;
        }

        // 3. Fallback: free Wikimedia/Wikipedia APIs (parallel with 7s cap)
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(7));

        var tasks = new List<Task<List<ImageCandidate>>>();
        if (!string.IsNullOrWhiteSpace(cleanApiQuery))
        {
            string illusQuery = cleanApiQuery.Contains("illustration", StringComparison.OrdinalIgnoreCase) ||
                                cleanApiQuery.Contains("イラスト", StringComparison.Ordinal)
                ? cleanApiQuery
                : $"{cleanApiQuery} illustration";
            tasks.Add(QueryCommonsImagesAsync(illusQuery, limit, cts.Token));
            tasks.Add(QueryCommonsImagesAsync(cleanApiQuery, limit, cts.Token));
        }
        if (!string.IsNullOrWhiteSpace(fallbackJapaneseTerm))
            tasks.Add(QueryWikipediaImagesAsync("ja.wikipedia.org", fallbackJapaneseTerm.Trim(), limit, cts.Token));
        if (!string.IsNullOrWhiteSpace(cleanApiQuery))
            tasks.Add(QueryWikipediaImagesAsync("en.wikipedia.org", cleanApiQuery, limit, cts.Token));

        var batches = await Task.WhenAll(tasks);
        foreach (var batch in batches)
        {
            Merge(batch);
            if (results.Count >= limit) break;
        }

        return results;
    }

    private static async Task<List<ImageCandidate>> QueryPixabayImagesAsync(
        string apiKey,
        string query,
        string imageType,
        int limit,
        CancellationToken ct)
    {
        var list = new List<ImageCandidate>();
        bool hasJapanese = query.Any(c => (c >= '\u3040' && c <= '\u30FF') || (c >= '\u4E00' && c <= '\u9FFF'));
        string lang = hasJapanese ? "ja" : "en";
        int perPage = Math.Clamp(limit, 3, 20);
        string url =
            $"https://pixabay.com/api/?key={Uri.EscapeDataString(apiKey)}" +
            $"&q={Uri.EscapeDataString(query)}&lang={lang}&image_type={imageType}" +
            $"&safesearch=true&per_page={perPage}";
        try
        {
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return list;

            string json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("hits", out var hits))
                return list;

            foreach (var hit in hits.EnumerateArray())
            {
                string thumb = hit.TryGetProperty("webformatURL", out var w)
                    ? w.GetString() ?? string.Empty
                    : (hit.TryGetProperty("previewURL", out var p) ? p.GetString() ?? string.Empty : string.Empty);
                string tags = hit.TryGetProperty("tags", out var t) ? t.GetString() ?? query : query;
                string pageUrl = hit.TryGetProperty("pageURL", out var pu) ? pu.GetString() ?? thumb : thumb;
                if (!string.IsNullOrWhiteSpace(thumb))
                    list.Add(new ImageCandidate(tags, thumb, pageUrl));
            }
        }
        catch
        {
            // Ignore network errors cleanly
        }
        return list;
    }

    private static async Task<List<ImageCandidate>> QueryGoogleCustomSearchImagesAsync(
        string apiKey,
        string cx,
        string query,
        int limit,
        CancellationToken ct)
    {
        var list = new List<ImageCandidate>();
        int num = Math.Clamp(limit, 1, 10);
        string url =
            $"https://www.googleapis.com/customsearch/v1?key={Uri.EscapeDataString(apiKey)}" +
            $"&cx={Uri.EscapeDataString(cx)}&q={Uri.EscapeDataString(query)}" +
            $"&searchType=image&num={num}&safe=active";
        try
        {
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return list;

            string json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("items", out var items))
                return list;

            foreach (var item in items.EnumerateArray())
            {
                string link = item.TryGetProperty("link", out var l) ? l.GetString() ?? string.Empty : string.Empty;
                string title = item.TryGetProperty("title", out var t) ? t.GetString() ?? query : query;
                string thumb = link;
                if (item.TryGetProperty("image", out var img) && img.TryGetProperty("thumbnailLink", out var tl))
                    thumb = tl.GetString() ?? link;
                string ctx = item.TryGetProperty("image", out var img2) && img2.TryGetProperty("contextLink", out var cl)
                    ? cl.GetString() ?? link
                    : link;

                if (!string.IsNullOrWhiteSpace(thumb))
                    list.Add(new ImageCandidate(title, thumb, ctx));
            }
        }
        catch
        {
            // Fallback cleanly to Wikimedia if Google API fails or hits quota
        }
        return list;
    }

    private static bool IsLikelyIrrelevantTitle(string title)
    {
        string lower = (title ?? string.Empty).ToLowerInvariant();
        foreach (var bad in ExcludedTitleTerms)
        {
            if (lower.Contains(bad)) return true;
        }
        return false;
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
            $"&gsrsearch={Uri.EscapeDataString(query)}&gsrlimit={Math.Clamp(limit * 3, 10, 24)}" +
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
