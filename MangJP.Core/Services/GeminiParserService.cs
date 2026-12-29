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
    public AiTokenUsage? Usage { get; set; }
    public string? ErrorMessage { get; set; }
    public bool Success => string.IsNullOrEmpty(ErrorMessage) && Items.Count > 0;
}

public sealed class KanjiAnalysisResult
{
    public KanjiAnalysis? Analysis { get; set; }
    public AiTokenUsage? Usage { get; set; }
    public string? ErrorMessage { get; set; }
    public bool Success => string.IsNullOrEmpty(ErrorMessage) && Analysis != null;
}

public sealed class GeminiParserService
{
    private static readonly HttpClient SharedHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(180)
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public Task<GeminiParseResult> ParseAsync(
        string apiKey,
        string model,
        string? rawText,
        byte[]? imageBytes = null,
        string imageMimeType = "image/png",
        CancellationToken ct = default,
        bool compactMode = true)
    {
        var list = imageBytes is { Length: > 0 }
            ? new List<(byte[] Bytes, string MimeType)> { (imageBytes, imageMimeType) }
            : [];
        return ParseAsync(apiKey, model, rawText, list, ct, compactMode);
    }

    public async Task<GeminiParseResult> ParseAsync(
        string apiKey,
        string model,
        string? rawText,
        List<(byte[] Bytes, string MimeType)> images,
        CancellationToken ct = default,
        bool compactMode = true)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new GeminiParseResult
            {
                ErrorMessage = "Chưa cấu hình Gemini API Key. Hãy nhập key miễn phí từ Google AI Studio trong Cài đặt."
            };
        }

        var validImages = images.Where(i => i.Bytes is { Length: > 0 }).ToList();
        if (string.IsNullOrWhiteSpace(rawText) && validImages.Count == 0)
        {
            return new GeminiParseResult
            {
                ErrorMessage = "Vui lòng nhập nội dung chữ hoặc chọn/dán ảnh để AI phân tích."
            };
        }

        var parts = new List<object>
        {
            new
            {
                text = BuildPrompt(rawText, compactMode)
            }
        };

        foreach (var img in validImages)
        {
            parts.Add(new
            {
                inlineData = new
                {
                    mimeType = img.MimeType,
                    data = Convert.ToBase64String(img.Bytes)
                }
            });
        }

        var (ok, responseText, error) = await SendGenerateContentWithFallbackAsync(
            apiKey, model, parts, 0.2, "application/json", ct);
        if (!ok)
            return new GeminiParseResult { ErrorMessage = error };

        return ParseGeminiApiResponse(responseText);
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
        sb.AppendLine("Đổi các mục sau sang Kanji chuẩn (kèm kana, nghĩa VI) bằng JSON:");
        foreach (var item in items)
        {
            sb.AppendLine($"{item.Term} | {item.Reading} | {item.Meaning}");
        }

        return await ParseAsync(apiKey, model, sb.ToString(), null, "image/png", ct);
    }

    public static GeminiParseResult ParseGeminiApiResponse(string responseJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(responseJson);
            var usage = ExtractUsageMetadata(doc);
            if (!doc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
            {
                return new GeminiParseResult { Usage = usage, ErrorMessage = "Gemini không trả về kết quả nào." };
            }

            var firstCandidate = candidates[0];
            if (!firstCandidate.TryGetProperty("content", out var content)
                || !content.TryGetProperty("parts", out var parts)
                || parts.GetArrayLength() == 0)
            {
                return new GeminiParseResult { Usage = usage, ErrorMessage = "Phản hồi từ Gemini không chứa nội dung." };
            }

            string? rawModelText = null;
            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty("thought", out var th) && th.ValueKind == JsonValueKind.True)
                    continue;
                if (part.TryGetProperty("text", out var t))
                {
                    rawModelText = t.GetString();
                    break;
                }
            }
            rawModelText ??= parts[0].GetProperty("text").GetString();
            if (string.IsNullOrWhiteSpace(rawModelText))
            {
                return new GeminiParseResult { Usage = usage, ErrorMessage = "Nội dung JSON từ Gemini bị trống." };
            }

            string cleaned = StripCodeFences(rawModelText).Trim();
            GeminiStructuredDto? dto;
            if (cleaned.StartsWith('['))
            {
                var bareItems = JsonSerializer.Deserialize<List<GeminiItemDto>>(cleaned, JsonOptions);
                dto = new GeminiStructuredDto { Items = bareItems };
            }
            else
            {
                int firstBrace = cleaned.IndexOf('{');
                int firstBracket = cleaned.IndexOf('[');
                if (firstBracket >= 0 && (firstBrace < 0 || firstBracket < firstBrace))
                {
                    int lastBracket = cleaned.LastIndexOf(']');
                    if (lastBracket > firstBracket)
                    {
                        var bareItems = JsonSerializer.Deserialize<List<GeminiItemDto>>(cleaned[firstBracket..(lastBracket + 1)], JsonOptions);
                        dto = new GeminiStructuredDto { Items = bareItems };
                    }
                    else
                    {
                        dto = JsonSerializer.Deserialize<GeminiStructuredDto>(cleaned, JsonOptions);
                    }
                }
                else
                {
                    int lastBrace = cleaned.LastIndexOf('}');
                    if (firstBrace >= 0 && lastBrace > firstBrace)
                        cleaned = cleaned[firstBrace..(lastBrace + 1)];
                    dto = JsonSerializer.Deserialize<GeminiStructuredDto>(cleaned, JsonOptions);
                }
            }
            if (dto?.Items == null || dto.Items.Count == 0)
            {
                return new GeminiParseResult { Usage = usage, ErrorMessage = "Không trích xuất được từ vựng hoặc ngữ pháp nào." };
            }

            var items = dto.Items
                .Select(x => new
                {
                    Kind = x.K ?? x.Type,
                    Term = (x.T ?? x.Term)?.Trim() ?? string.Empty,
                    Reading = (x.R ?? x.Reading)?.Trim() ?? string.Empty,
                    Meaning = (x.M ?? x.Meaning)?.Trim() ?? string.Empty,
                    ExampleJp = (x.Ej ?? x.ExampleJp)?.Trim() ?? string.Empty,
                    ExampleVi = (x.Ev ?? x.ExampleVi)?.Trim() ?? string.Empty,
                    Note = (x.N ?? x.Note)?.Trim() ?? string.Empty
                })
                .Where(x => !string.IsNullOrWhiteSpace(x.Term) || !string.IsNullOrWhiteSpace(x.Meaning))
                .Select(x => new StudyItem
                {
                    Type = ParseType(x.Kind),
                    Term = x.Term,
                    Reading = NormalizeReadingForTerm(x.Term, x.Reading),
                    Meaning = x.Meaning,
                    ExampleJp = x.ExampleJp,
                    ExampleVi = x.ExampleVi,
                    Note = x.Note,
                    Status = MasteryStatus.New
                })
                .ToList();

            string? rawTitle = dto.Title ?? dto.DeckTitle;
            return new GeminiParseResult
            {
                DeckTitle = string.IsNullOrWhiteSpace(rawTitle)
                    ? $"Bài học {DateTime.Now:dd/MM}"
                    : rawTitle.Trim(),
                Items = items,
                Usage = usage
            };
        }
        catch (Exception ex)
        {
            return new GeminiParseResult { ErrorMessage = $"Lỗi đọc JSON từ Gemini: {ex.Message}" };
        }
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

    private static string BuildPrompt(string? rawText, bool compactMode = true)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Trích xuất TẤT CẢ từ vựng, chữ cái (Hiragana/Katakana), Kanji, ngữ pháp từ nguồn thành JSON gọn (bỏ qua key rỗng để tiết kiệm token):");
        if (compactMode)
        {
            sb.AppendLine("""{"title":"Tên bộ ngắn","items":[{"k":"V|G|N","t":"Từ/chữ JP","r":"Hiragana/Katakana","m":"Nghĩa VI ngắn","ej":"Ví dụ JP (chỉ lấy nếu nguồn có)","ev":"Nghĩa ví dụ","n":"Ghi chú ngắn (nếu có)"}]}""");
            sb.AppendLine("Quy tắc: bỏ qua k nếu là từ vựng (V); không tự bịa ej/ev/n khi nguồn không có.");
            sb.AppendLine("Quy tắc CÁCH ĐỌC (r): Nếu từ/mục (t) có chứa chữ Kanji, BẮT BUỘC ghi r bằng Hiragana/Katakana (VD: 生意気な → なまいきな, 食べる → たべる), TUYỆT ĐỐI KHÔNG dùng Romaji hay chữ tiếng Việt. Chỉ khi từ (t) thuần Hiragana/Katakana (không có Kanji) mới được phép giữ cách đọc Romaji/như nguồn.");
            sb.AppendLine("Quy tắc KANJI: Nếu nguồn là bài học Kanji (có chữ Kanji lớn đứng riêng + âm On/Kun + từ ghép), BẮT BUỘC trích xuất cả chữ Kanji ĐỨNG MỘT MÌNH thành 1 mục riêng (t=chữ Kanji đơn, r=cả âm On/Kun nếu có VD 'チュウ / と.める', m=âm Hán Việt + nghĩa chính, n=BẮT BUỘC chép đầy đủ câu chuyện/mẹo nhớ 'MẸO:' và bộ thủ 'BỘ:' từ nguồn nếu có — VD: 'Bộ: 廿 NHẬP, 巾 CÂN, 广 NGHIỄM. Mẹo: dưới mái nhà 广 có 20 廿 cái ghế ngồi 席 bằng vải 巾'; chỉ ghi 'Kanji đơn' nếu nguồn không có mẹo/bộ thủ), VÀ trích xuất tất cả từ ghép đi kèm.");
        }
        else
        {
            sb.AppendLine("""{"title":"Tên bộ ngắn","items":[{"k":"V|G|N","t":"Từ/chữ JP","r":"Hiragana/Katakana","m":"Nghĩa VI rõ ràng","ej":"1 câu ví dụ JP tự nhiên (nếu nguồn chưa có hãy tạo câu ngắn)","ev":"Nghĩa VI câu ví dụ","n":"Âm Hán Việt / bộ thủ & câu chuyện ghi nhớ / ghi chú ngữ pháp"}]}""");
            sb.AppendLine("Quy tắc: bỏ qua k nếu là từ vựng (V); nếu bảng chữ cái dài (>25 mục) không cần tạo ví dụ ej/ev.");
            sb.AppendLine("Quy tắc CÁCH ĐỌC (r): Nếu từ/mục (t) có chứa chữ Kanji, BẮT BUỘC ghi r bằng Hiragana/Katakana (VD: 生意気な → なまいきな, 食べる → たべる), TUYỆT ĐỐI KHÔNG dùng Romaji hay chữ tiếng Việt. Chỉ khi từ (t) thuần Hiragana/Katakana (không có Kanji) mới được phép giữ cách đọc Romaji/như nguồn.");
            sb.AppendLine("Quy tắc KANJI: Nếu nguồn là bài học Kanji, BẮT BUỘC trích xuất cả chữ Kanji ĐỨNG MỘT MÌNH thành 1 mục riêng (r=cả âm On/Kun, m=âm Hán Việt + nghĩa chính, n=BẮT BUỘC giữ nguyên câu chuyện/mẹo nhớ 'MẸO:' và bộ thủ 'BỘ:' từ slide/ảnh nếu có — TUYỆT ĐỐI không bỏ qua; nếu nguồn không có mẹo nhớ thì có thể viết 1 câu mẹo ngắn dễ nhớ) VÀ tất cả các từ ghép đi kèm.");
        }

        if (!string.IsNullOrWhiteSpace(rawText))
        {
            sb.AppendLine("Nguồn:");
            sb.AppendLine(rawText);
        }

        return sb.ToString();
    }

    /// <summary>
    /// Ensures Kanji terms never keep plain ASCII Romaji as their reading — converts Romaji to Hiragana automatically.
    /// Pure Hiragana/Katakana terms keep their original reading (e.g. Romaji or Kana) as provided.
    /// </summary>
    public static string NormalizeReadingForTerm(string? term, string? reading)
    {
        string r = (reading ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(term) || string.IsNullOrWhiteSpace(r))
            return r;

        bool hasKanji = term.Any(c => c is >= '\u4E00' and <= '\u9FFF');
        if (!hasKanji)
            return r;

        bool hasKana = r.Any(c => c is >= '\u3040' and <= '\u30FF');
        if (hasKana)
            return r;

        // Only auto-convert pure ASCII Romaji (no Vietnamese diacritics)
        bool isPureAsciiRomaji = r.All(c => (c is >= 'a' and <= 'z') || (c is >= 'A' and <= 'Z') || c is ' ' or '-' or '\'' or '.');
        if (!isPureAsciiRomaji)
            return r;

        string converted = JapaneseKanaConverter.ToHiragana(r.ToLowerInvariant()).Trim();
        return string.IsNullOrWhiteSpace(converted) ? r : converted;
    }

    private static StudyItemType ParseType(string? type) => type?.Trim().ToLowerInvariant() switch
    {
        "g" or "grammar" or "ngữ pháp" => StudyItemType.Grammar,
        "n" or "note" or "ghi chú" => StudyItemType.Note,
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

    public async Task<(bool Success, string Text, string? ErrorMessage, AiTokenUsage? Usage)> ExtractNoteFromImageAsync(
        string apiKey,
        string model,
        byte[] imageBytes,
        string mimeType,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return (false, string.Empty, "Chưa cấu hình Gemini API Key trong Cài đặt.", null);
        if (imageBytes is not { Length: > 0 })
            return (false, string.Empty, "Ảnh trống hoặc không hợp lệ.", null);

        string prompt = """
            Chép lại CHÍNH XÁC toàn bộ nội dung trong ảnh để dán vào ghi chú:
            1. Giữ nguyên thứ tự, phân cấp thụt đầu dòng (2 dấu cách "  " cho mỗi cấp).
            2. Giữ nguyên gạch đầu dòng "• " / "- " hoặc đánh số "1. ", "2. ", tiêu đề "# ".
            3. Giữ chính xác Kanji, Kana, Furigana dạng Kanji (kana) và tiếng Việt.
            4. Chỉ trả về text thuần, không bọc ``` hay thêm lời bình.
            """;

        var parts = new List<object>
        {
            new { text = prompt },
            new
            {
                inlineData = new
                {
                    mimeType = string.IsNullOrWhiteSpace(mimeType) ? "image/png" : mimeType,
                    data = Convert.ToBase64String(imageBytes)
                }
            }
        };

        var (ok, responseText, error) = await SendGenerateContentWithFallbackAsync(
            apiKey, model, parts, 0.1, null, ct);
        if (!ok)
            return (false, string.Empty, error, null);

        try
        {
            using var doc = JsonDocument.Parse(responseText);
            var usage = ExtractUsageMetadata(doc);
            string? text = doc.RootElement
                .GetProperty("candidates")[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString();

            if (string.IsNullOrWhiteSpace(text))
                return (false, string.Empty, "AI không trích xuất được nội dung từ ảnh.", usage);

            return (true, text.Trim(), null, usage);
        }
        catch (Exception ex)
        {
            return (false, string.Empty, $"Lỗi đọc kết quả Gemini API: {ex.Message}", null);
        }
    }

    public async Task<(bool Success, string Solution, string? ErrorMessage, AiTokenUsage? Usage)> SolveExerciseAsync(
        string apiKey,
        string model,
        string? rawText,
        IReadOnlyList<(byte[] Bytes, string MimeType)>? images = null,
        string? focusMode = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return (false, string.Empty, "Chưa có Gemini API Key. Vui lòng liên hệ Admin để cấu hình trên hệ thống.", null);

        bool hasText = !string.IsNullOrWhiteSpace(rawText);
        bool hasImages = images is { Count: > 0 };
        if (!hasText && !hasImages)
            return (false, string.Empty, "Vui lòng dán/nhập đề bài hoặc đính kèm ít nhất 1 ảnh bài tập.", null);

        string focusLine = string.IsNullOrWhiteSpace(focusMode)
            ? string.Empty
            : $"Trọng tâm giải: {focusMode}.";

        string prompt = $"""
            Giải bài tập tiếng Nhật từ ảnh/văn bản bằng tiếng Việt.
            {focusLine}
            QUY TẮC BẮT BUỘC:
            - KHÔNG chào hỏi, KHÔNG mở bài/kết bài. Vào thẳng câu 1.
            - Trình bày CỰC KỲ NGẮN GỌN, đi thẳng vào trọng tâm (KHÔNG dùng markdown ** hay ### hay bảng).
            - Đúng mẫu sau cho mỗi câu:
              Câu 1:
              - Đề: (chép nguyên câu đề bài)
              - Dịch: (dịch nghĩa tiếng Việt ngắn)
              - Đáp án: (ghi rõ đáp án đúng)
              - Giải thích: (tối đa 1–2 câu súc tích; nếu trắc nghiệm nêu nhanh vì sao đáp án kia sai)
            - Cuối bài thêm mục ngắn:
              📌 Cần nhớ:
              - từ (hiragana) - nghĩa ngắn
            """;

        var parts = new List<object> { new { text = prompt } };
        if (hasText)
            parts.Add(new { text = $"Nội dung đề bài:\n{rawText!.Trim()}" });

        if (hasImages)
        {
            foreach (var img in images!)
            {
                if (img.Bytes is { Length: > 0 })
                {
                    parts.Add(new
                    {
                        inline_data = new
                        {
                            mime_type = string.IsNullOrWhiteSpace(img.MimeType) ? "image/png" : img.MimeType,
                            data = Convert.ToBase64String(img.Bytes)
                        }
                    });
                }
            }
        }

        var (ok, responseText, error) = await SendGenerateContentWithFallbackAsync(
            apiKey, model, parts, 0.2, null, ct);
        if (!ok)
            return (false, string.Empty, error, null);

        try
        {
            using var doc = JsonDocument.Parse(responseText);
            var usage = ExtractUsageMetadata(doc);
            string? text = doc.RootElement
                .GetProperty("candidates")[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString();

            if (string.IsNullOrWhiteSpace(text))
                return (false, string.Empty, "AI không trả về lời giải cho bài tập này.", usage);

            return (true, text.Trim(), null, usage);
        }
        catch (Exception ex)
        {
            return (false, string.Empty, $"Lỗi đọc kết quả Gemini API: {ex.Message}", null);
        }
    }

    private static async Task<(bool Success, string ResponseText, string? ErrorMessage)> SendGenerateContentWithFallbackAsync(
        string apiKey,
        string model,
        List<object> parts,
        double temperature,
        string? responseMimeType,
        CancellationToken ct)
    {
        string safeModel = string.IsNullOrWhiteSpace(model)
            ? "gemini-3-flash-preview"
            : model.Trim();
        string[] candidateModels = new[]
            {
                safeModel,
                "gemini-3-flash-preview",
                "gemini-flash-lite-latest",
                "gemini-3.1-flash-lite-preview",
                "gemini-3.5-flash-lite"
            }
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        string? lastError = null;

        foreach (string candidateModel in candidateModels)
        {
            foreach (bool disableThinking in new[] { true, false })
            {
                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attemptCts.CancelAfter(TimeSpan.FromSeconds(28));

                try
                {
                    string bodyJson = SerializeRequestPayload(parts, temperature, responseMimeType, disableThinking);
                    string endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{candidateModel}:generateContent";
                    using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
                    request.Headers.Add("x-goog-api-key", apiKey.Trim());
                    request.Content = new StringContent(bodyJson, Encoding.UTF8, "application/json");
                    using var response = await SharedHttpClient.SendAsync(request, attemptCts.Token);
                    string responseText = await response.Content.ReadAsStringAsync(attemptCts.Token);

                    if (response.IsSuccessStatusCode)
                        return (true, responseText, null);

                    int code = (int)response.StatusCode;
                    lastError = $"Gemini API ({candidateModel}) lỗi ({code}): {ExtractApiError(responseText)}";

                    // Some models reject thinkingConfig with 400; retry once without thinkingConfig
                    if (code == 400 && disableThinking)
                        continue;

                    if (code is 429 or 500 or 502 or 503 or 504 or 404)
                        break;

                    return (false, string.Empty, lastError);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    lastError = $"Model {candidateModel} phản hồi quá chậm (>28s).";
                    break;
                }
                catch (OperationCanceledException)
                {
                    return (false, string.Empty, "Đã hủy yêu cầu Gemini AI.");
                }
                catch (Exception ex)
                {
                    lastError = $"Lỗi kết nối ({candidateModel}): {ex.Message}";
                    break;
                }
            }
        }

        return (false, string.Empty, lastError ?? "Gemini API không phản hồi.");
    }

    public static List<string> ExtractUniqueKanji(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var result = new List<string>();
        var seen = new HashSet<char>();
        foreach (char c in text)
        {
            if (c >= '\u4E00' && c <= '\u9FFF' && seen.Add(c))
                result.Add(c.ToString());
        }
        return result;
    }

    public async Task<KanjiAnalysisResult> AnalyzeKanjiAsync(
        string apiKey,
        string model,
        string kanji,
        CancellationToken ct = default)
    {
        string target = kanji.Trim();
        if (string.IsNullOrWhiteSpace(target))
            return new KanjiAnalysisResult { ErrorMessage = "Chưa chọn chữ Kanji để phân tích." };
        if (string.IsNullOrWhiteSpace(apiKey))
            return new KanjiAnalysisResult { ErrorMessage = "Chưa có Gemini API Key. Vui lòng liên hệ Admin để cấu hình trên hệ thống." };

        string prompt = $$"""
            Phân tích chữ Kanji tiếng Nhật: "{{target}}"
            Trả về DUY NHẤT JSON ngắn gọn đúng schema:
            {"hv":"Hán Việt in hoa","m":"Nghĩa tiếng Việt ngắn gọn","on":"Âm On (Katakana, cách bằng ,)","kun":"Âm Kun (Hiragana, cách bằng ,)","rad":"Bộ thủ cấu thành (tên + nghĩa ngắn)","st":"Số nét · JLPT (VD: 8 nét · N4)","mn":"1-2 câu mẹo nhớ dễ thuộc bằng tiếng Việt","ex":[{"w":"từ ghép","r":"hiragana","m":"nghĩa Việt"}]}
            Mảng ex gồm 4 từ ghép thông dụng nhất chứa chữ "{{target}}".
            """;

        var parts = new List<object> { new { text = prompt } };
        var (ok, responseText, error) = await SendGenerateContentWithFallbackAsync(
            apiKey, model, parts, 0.2, "application/json", ct);
        if (!ok)
            return new KanjiAnalysisResult { ErrorMessage = error };

        try
        {
            using var doc = JsonDocument.Parse(responseText);
            var usage = ExtractUsageMetadata(doc);
            string? text = doc.RootElement
                .GetProperty("candidates")[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString();

            if (string.IsNullOrWhiteSpace(text))
                return new KanjiAnalysisResult { ErrorMessage = "AI không trả về dữ liệu phân tích Kanji.", Usage = usage };

            var parsed = ParseKanjiAnalysisJson(target, text);
            if (parsed == null)
                return new KanjiAnalysisResult { ErrorMessage = "Không đọc được định dạng JSON phân tích Kanji.", Usage = usage };

            return new KanjiAnalysisResult { Analysis = parsed, Usage = usage };
        }
        catch (Exception ex)
        {
            return new KanjiAnalysisResult { ErrorMessage = $"Lỗi phân tích phản hồi AI: {ex.Message}" };
        }
    }

    public static KanjiAnalysis? ParseKanjiAnalysisJson(string kanji, string rawText)
    {
        try
        {
            string clean = StripCodeFences(rawText);
            using var doc = JsonDocument.Parse(clean);
            var root = doc.RootElement;
            static string GetStr(JsonElement el, string prop) =>
                el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";

            var analysis = new KanjiAnalysis
            {
                Id = kanji.Trim(),
                Kanji = kanji.Trim(),
                SinoVietnamese = GetStr(root, "hv"),
                Meaning = GetStr(root, "m"),
                OnYomi = GetStr(root, "on"),
                KunYomi = GetStr(root, "kun"),
                Radicals = GetStr(root, "rad"),
                StrokeInfo = GetStr(root, "st"),
                Mnemonic = GetStr(root, "mn"),
                UpdatedAtUtc = DateTime.UtcNow
            };

            if (root.TryGetProperty("ex", out var exArr) && exArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in exArr.EnumerateArray())
                {
                    string w = GetStr(item, "w");
                    if (string.IsNullOrWhiteSpace(w)) continue;
                    analysis.Compounds.Add(new KanjiCompound
                    {
                        Word = w,
                        Reading = GetStr(item, "r"),
                        Meaning = GetStr(item, "m")
                    });
                }
            }

            return analysis;
        }
        catch
        {
            return null;
        }
    }

    private static string SerializeRequestPayload(List<object> parts, double temperature, string? responseMimeType, bool disableThinking)
    {
        var generationConfig = new Dictionary<string, object>
        {
            ["temperature"] = temperature
        };
        if (!string.IsNullOrWhiteSpace(responseMimeType))
            generationConfig["responseMimeType"] = responseMimeType;
        if (disableThinking)
            generationConfig["thinkingConfig"] = new { thinkingBudget = 0 };

        var payload = new
        {
            contents = new[] { new { parts } },
            generationConfig
        };
        return JsonSerializer.Serialize(payload);
    }

    public static AiTokenUsage? ExtractUsageMetadata(JsonDocument doc)
    {
        if (!doc.RootElement.TryGetProperty("usageMetadata", out var meta))
            return null;

        int prompt = meta.TryGetProperty("promptTokenCount", out var p) && p.TryGetInt32(out int pv) ? pv : 0;
        int output = meta.TryGetProperty("candidatesTokenCount", out var o) && o.TryGetInt32(out int ov) ? ov : 0;
        int total = meta.TryGetProperty("totalTokenCount", out var t) && t.TryGetInt32(out int tv) ? tv : prompt + output;
        if (prompt == 0 && output == 0 && total == 0)
            return null;

        return new AiTokenUsage
        {
            PromptTokens = prompt,
            OutputTokens = output,
            TotalTokens = total
        };
    }

    private sealed class GeminiStructuredDto
    {
        public string? DeckTitle { get; set; }
        public string? Title { get; set; }
        public List<GeminiItemDto>? Items { get; set; }
    }

    private sealed class GeminiItemDto
    {
        public string? Type { get; set; }
        public string? K { get; set; }
        public string? Term { get; set; }
        public string? T { get; set; }
        public string? Reading { get; set; }
        public string? R { get; set; }
        public string? Meaning { get; set; }
        public string? M { get; set; }
        public string? ExampleJp { get; set; }
        public string? Ej { get; set; }
        public string? ExampleVi { get; set; }
        public string? Ev { get; set; }
        public string? Note { get; set; }
        public string? N { get; set; }
    }
}
