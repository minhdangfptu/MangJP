using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MangJP.Core.Models;

namespace MangJP.Core.Services;

public sealed class GeminiParseResult
{
    public string DeckTitle { get; set; } = string.Empty;
    public List<StudyItem> Items { get; set; } = [];
    public string? ErrorMessage { get; set; }
    public bool Success => string.IsNullOrEmpty(ErrorMessage) && Items.Count > 0;
}

public sealed class GeminiParserService
{
    private static readonly HttpClient SharedHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(60)
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<GeminiParseResult> ParseAsync(
        string apiKey,
        string model,
        string? rawText,
        byte[]? imageBytes = null,
        string imageMimeType = "image/png",
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new GeminiParseResult
            {
                ErrorMessage = "Chưa cấu hình Gemini API Key. Hãy nhập key miễn phí từ Google AI Studio trong Cài đặt."
            };
        }

        if (string.IsNullOrWhiteSpace(rawText) && (imageBytes == null || imageBytes.Length == 0))
        {
            return new GeminiParseResult
            {
                ErrorMessage = "Vui lòng nhập nội dung chữ hoặc chọn/dán ảnh để AI phân tích."
            };
        }

        string safeModel = string.IsNullOrWhiteSpace(model) || model.Trim() == "gemini-2.5-flash"
            ? "gemini-3.5-flash-lite"
            : model.Trim();
        string endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{safeModel}:generateContent";

        var parts = new List<object>
        {
            new
            {
                text = BuildPrompt(rawText)
            }
        };

        if (imageBytes is { Length: > 0 })
        {
            parts.Add(new
            {
                inlineData = new
                {
                    mimeType = imageMimeType,
                    data = Convert.ToBase64String(imageBytes)
                }
            });
        }

        var payload = new
        {
            contents = new[]
            {
                new { parts }
            },
            generationConfig = new
            {
                temperature = 0.2,
                responseMimeType = "application/json"
            }
        };

        try
        {
            string bodyJson = JsonSerializer.Serialize(payload);
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Add("x-goog-api-key", apiKey.Trim());
            request.Content = new StringContent(bodyJson, Encoding.UTF8, "application/json");
            using var response = await SharedHttpClient.SendAsync(request, ct);
            string responseText = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                return new GeminiParseResult
                {
                    ErrorMessage = $"Gemini API lỗi ({(int)response.StatusCode}): {ExtractApiError(responseText)}"
                };
            }

            return ParseGeminiApiResponse(responseText);
        }
        catch (TaskCanceledException)
        {
            return new GeminiParseResult { ErrorMessage = "Hết thời gian chờ phản hồi từ Gemini API." };
        }
        catch (Exception ex)
        {
            return new GeminiParseResult { ErrorMessage = $"Lỗi kết nối Gemini API: {ex.Message}" };
        }
    }

    public async Task<GeminiParseResult> ConvertToKanjiAsync(
        string apiKey,
        string model,
        IReadOnlyList<StudyItem> items,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new GeminiParseResult
            {
                ErrorMessage = "Chưa cấu hình Gemini API Key trong Cài đặt để chuyển sang Kanji."
            };
        }

        if (items.Count == 0)
            return new GeminiParseResult { ErrorMessage = "Chưa có thẻ nào để chuyển sang Kanji." };

        var sb = new StringBuilder();
        sb.AppendLine("Hãy chuyển các từ/câu tiếng Nhật (đang ở dạng Romaji hoặc Hiragana/Katakana) sau đây sang dạng Kanji chuẩn thường dùng trong tiếng Nhật, đồng thời giữ/chuẩn hóa cách đọc Hiragana và nghĩa tiếng Việt.");
        sb.AppendLine("Danh sách đầu vào:");
        foreach (var item in items)
        {
            sb.AppendLine($"- term: \"{item.Term}\", reading: \"{item.Reading}\", meaning: \"{item.Meaning}\"");
        }

        return await ParseAsync(apiKey, model, sb.ToString(), null, "image/png", ct);
    }

    public static GeminiParseResult ParseGeminiApiResponse(string responseJson)
    {
        using var doc = JsonDocument.Parse(responseJson);
        if (!doc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
        {
            return new GeminiParseResult { ErrorMessage = "Gemini không trả về kết quả nào." };
        }

        var firstCandidate = candidates[0];
        if (!firstCandidate.TryGetProperty("content", out var content)
            || !content.TryGetProperty("parts", out var parts)
            || parts.GetArrayLength() == 0)
        {
            return new GeminiParseResult { ErrorMessage = "Phản hồi từ Gemini không chứa nội dung." };
        }

        string? rawModelText = parts[0].GetProperty("text").GetString();
        if (string.IsNullOrWhiteSpace(rawModelText))
        {
            return new GeminiParseResult { ErrorMessage = "Nội dung JSON từ Gemini bị trống." };
        }

        string cleaned = StripCodeFences(rawModelText);
        var dto = JsonSerializer.Deserialize<GeminiStructuredDto>(cleaned, JsonOptions);
        if (dto?.Items == null || dto.Items.Count == 0)
        {
            return new GeminiParseResult { ErrorMessage = "Không trích xuất được từ vựng hoặc ngữ pháp nào." };
        }

        var items = dto.Items
            .Where(x => !string.IsNullOrWhiteSpace(x.Term) || !string.IsNullOrWhiteSpace(x.Meaning))
            .Select(x => new StudyItem
            {
                Type = ParseType(x.Type),
                Term = x.Term?.Trim() ?? string.Empty,
                Reading = x.Reading?.Trim() ?? string.Empty,
                Meaning = x.Meaning?.Trim() ?? string.Empty,
                ExampleJp = x.ExampleJp?.Trim() ?? string.Empty,
                ExampleVi = x.ExampleVi?.Trim() ?? string.Empty,
                Note = x.Note?.Trim() ?? string.Empty,
                Status = MasteryStatus.New
            })
            .ToList();

        return new GeminiParseResult
        {
            DeckTitle = string.IsNullOrWhiteSpace(dto.DeckTitle)
                ? $"Bài học {DateTime.Now:dd/MM}"
                : dto.DeckTitle.Trim(),
            Items = items
        };
    }

    public static GeminiParseResult ParseOfflineText(string rawText)
    {
        var items = new List<StudyItem>();
        var lines = rawText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string line in lines)
        {
            if (line.StartsWith('#') || line.StartsWith("//"))
                continue;

            string[] parts = line.Split(["\t", " - ", " – ", " | ", ": "], StringSplitOptions.TrimEntries);
            if (parts.Length >= 3)
            {
                items.Add(new StudyItem
                {
                    Type = StudyItemType.Vocabulary,
                    Term = parts[0],
                    Reading = parts[1],
                    Meaning = parts[2],
                    Note = parts.Length > 3 ? parts[3] : string.Empty
                });
            }
            else if (parts.Length == 2)
            {
                items.Add(new StudyItem
                {
                    Type = StudyItemType.Vocabulary,
                    Term = parts[0],
                    Reading = parts[0],
                    Meaning = parts[1]
                });
            }
        }

        return items.Count > 0
            ? new GeminiParseResult { DeckTitle = $"Nhập nhanh {DateTime.Now:dd/MM}", Items = items }
            : new GeminiParseResult { ErrorMessage = "Không nhận diện được định dạng dòng. Hãy dùng Gemini AI hoặc định dạng 'Từ - Cách đọc - Nghĩa'." };
    }

    private static string BuildPrompt(string? rawText)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Bạn là trợ lý học tiếng Nhật thông minh cho người Việt.");
        sb.AppendLine("Hãy phân tích văn bản và/hoặc hình ảnh được cung cấp, trích xuất TẤT CẢ từ vựng, chữ Kanji, mẫu ngữ pháp và ghi chú quan trọng cần học.");
        sb.AppendLine("Trả về DUY NHẤT một JSON hợp lệ theo schema sau:");
        sb.AppendLine("""
        {
          "deckTitle": "Tên ngắn gọn cho bộ bài học hôm nay",
          "items": [
            {
              "type": "Vocabulary | Grammar | Note",
              "term": "Từ tiếng Nhật (ưu tiên Kanji nếu có) hoặc mẫu ngữ pháp",
              "reading": "Cách đọc Hiragana/Katakana (nếu không có thì để rỗng)",
              "meaning": "Nghĩa tiếng Việt ngắn gọn, rõ ràng",
              "exampleJp": "1 câu ví dụ tiếng Nhật tự nhiên (nếu nguồn chưa có hãy tự tạo câu ngắn phù hợp)",
              "exampleVi": "Nghĩa tiếng Việt của câu ví dụ",
              "note": "Ghi chú ngữ pháp, âm Hán Việt hoặc sắc thái sử dụng (nếu có)"
            }
          ]
        }
        """);

        if (!string.IsNullOrWhiteSpace(rawText))
        {
            sb.AppendLine();
            sb.AppendLine("Nội dung người dùng nhập:");
            sb.AppendLine(rawText);
        }

        return sb.ToString();
    }

    private static StudyItemType ParseType(string? type) => type?.Trim().ToLowerInvariant() switch
    {
        "grammar" or "ngữ pháp" => StudyItemType.Grammar,
        "note" or "ghi chú" => StudyItemType.Note,
        _ => StudyItemType.Vocabulary
    };

    private static string StripCodeFences(string text)
    {
        string trimmed = text.Trim();
        if (trimmed.StartsWith("```"))
        {
            int firstNewline = trimmed.IndexOf('\n');
            if (firstNewline >= 0)
                trimmed = trimmed[(firstNewline + 1)..];
            if (trimmed.EndsWith("```"))
                trimmed = trimmed[..^3];
        }
        return trimmed.Trim();
    }

    private static string ExtractApiError(string responseText)
    {
        try
        {
            using var doc = JsonDocument.Parse(responseText);
            if (doc.RootElement.TryGetProperty("error", out var err)
                && err.TryGetProperty("message", out var msg))
            {
                return msg.GetString() ?? responseText;
            }
        }
        catch
        {
            // Ignore parse failure
        }
        return responseText.Length > 200 ? responseText[..200] : responseText;
    }

    private sealed class GeminiStructuredDto
    {
        public string? DeckTitle { get; set; }
        public List<GeminiItemDto>? Items { get; set; }
    }

    private sealed class GeminiItemDto
    {
        public string? Type { get; set; }
        public string? Term { get; set; }
        public string? Reading { get; set; }
        public string? Meaning { get; set; }
        public string? ExampleJp { get; set; }
        public string? ExampleVi { get; set; }
        public string? Note { get; set; }
    }
}
