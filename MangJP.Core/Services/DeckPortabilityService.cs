using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MangJP.Core.Models;

namespace MangJP.Core.Services;

public sealed record ImportedCardRow(string? DeckTitle, DeckCategory Category, StudyItem Item);

/// <summary>
/// Exports and imports decks/cards in CSV (Excel UTF-8 BOM), Anki TSV, and MăngJP JSON backup formats.
/// </summary>
public static class DeckPortabilityService
{
    private static readonly JsonSerializerOptions BackupJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string GenerateCsvTemplate()
    {
        var sb = new StringBuilder();
        sb.Append('\uFEFF'); // UTF-8 BOM for clean Excel opening
        sb.AppendLine(EscapeCsvField("MăngJP — Mẫu nhập dữ liệu Excel (.csv) — Xoá các dòng ví dụ bên dưới trước khi nhập"));
        sb.AppendLine("Bộ thẻ,Phân loại bộ,Loại thẻ,Từ / Ngữ pháp,Cách đọc (Kana),Nghĩa tiếng Việt,Ví dụ tiếng Nhật,Nghĩa ví dụ,Ghi chú");
        string[][] samples =
        [
            ["Bài 1 - Từ vựng", "Từ vựng", "Từ vựng", "食べる", "たべる", "ăn", "毎日朝ごはんを食べます。", "Tôi ăn sáng mỗi ngày.", "Động từ nhóm 2"],
            ["Bài 1 - Ngữ pháp", "Ngữ pháp", "Ngữ pháp", "〜てもいい", "てもいい", "được phép làm gì", "写真を撮ってもいいですか。", "Tôi chụp ảnh có được không?", "V-て + もいい"],
            ["Bài 1 - Kanji", "Kanji", "Từ vựng", "水", "スイ / みず", "THỦY — nước", "冷たい水を飲みます。", "Tôi uống nước lạnh.", "MẸO: Dòng nước chảy"]
        ];
        foreach (var row in samples)
            sb.AppendLine(string.Join(",", row.Select(EscapeCsvField)));
        return sb.ToString();
    }

    public static string GenerateAnkiTsvTemplate()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Term\tReading\tMeaning\tExampleJp\tExampleVi\tNote\tDeckTitle");
        sb.AppendLine("食べる\tたべる\tăn\t毎日朝ごはんを食べます。\tTôi ăn sáng mỗi ngày.\tĐộng từ nhóm 2\tBài 1 - Từ vựng");
        sb.AppendLine("飲む\tのむ\tuống\t水を飲みます。\tTôi uống nước.\tĐộng từ nhóm 1\tBài 1 - Từ vựng");
        return sb.ToString();
    }

    public static string ExportCsv(IEnumerable<StudyDeck> decks, IEnumerable<StudyItem> items)
    {
        var deckMap = decks.ToDictionary(d => d.Id, d => d);
        var sb = new StringBuilder();
        sb.Append('\uFEFF'); // UTF-8 BOM for clean Excel opening
        sb.AppendLine(EscapeCsvField($"MăngJP — Bảng dữ liệu học tập (Xuất ngày {DateTime.Now:dd/MM/yyyy HH:mm})"));
        sb.AppendLine("Bộ thẻ,Phân loại bộ,Loại thẻ,Từ / Ngữ pháp,Cách đọc (Kana),Nghĩa tiếng Việt,Ví dụ tiếng Nhật,Nghĩa ví dụ,Ghi chú");

        foreach (var item in items)
        {
            deckMap.TryGetValue(item.DeckId, out var deck);
            string[] cols =
            [
                deck?.Title ?? "Thư viện",
                (deck?.Category ?? DeckCategory.Vocabulary).ToDisplayName(),
                ItemTypeToVietnamese(item.Type),
                item.Term,
                item.Reading,
                item.Meaning,
                item.ExampleJp,
                item.ExampleVi,
                item.Note
            ];
            sb.AppendLine(string.Join(",", cols.Select(EscapeCsvField)));
        }

        return sb.ToString();
    }

    private static string ItemTypeToVietnamese(StudyItemType type) => type switch
    {
        StudyItemType.Grammar => "Ngữ pháp",
        StudyItemType.Note => "Ghi chú",
        _ => "Từ vựng"
    };

    public static string ExportAnkiTsv(IEnumerable<StudyDeck> decks, IEnumerable<StudyItem> items)
    {
        var deckMap = decks.ToDictionary(d => d.Id, d => d);
        var sb = new StringBuilder();
        foreach (var item in items)
        {
            deckMap.TryGetValue(item.DeckId, out var deck);
            string[] cols =
            [
                CleanTsvField(item.Term),
                CleanTsvField(item.Reading),
                CleanTsvField(item.Meaning),
                CleanTsvField(item.ExampleJp),
                CleanTsvField(item.ExampleVi),
                CleanTsvField(item.Note),
                CleanTsvField(deck?.Title ?? string.Empty)
            ];
            sb.AppendLine(string.Join("\t", cols));
        }
        return sb.ToString();
    }

    public static string ExportBackupJson(MangJpDatabase db, IReadOnlyCollection<string>? selectedDeckIds = null)
    {
        MangJpDatabase payload;
        if (selectedDeckIds == null || selectedDeckIds.Count == 0)
        {
            payload = db;
        }
        else
        {
            var idSet = selectedDeckIds.ToHashSet(StringComparer.Ordinal);
            payload = new MangJpDatabase
            {
                Decks = db.Decks.Where(d => idSet.Contains(d.Id)).ToList(),
                Items = db.Items.Where(i => idSet.Contains(i.DeckId)).ToList()
            };
        }

        return JsonSerializer.Serialize(payload, BackupJsonOptions);
    }

    public static List<ImportedCardRow> ImportCsvOrTsv(string content)
    {
        var rows = new List<ImportedCardRow>();
        if (string.IsNullOrWhiteSpace(content))
            return rows;

        string cleaned = content.TrimStart('\uFEFF');
        var records = SplitLines(cleaned);
        if (records.Count == 0)
            return rows;

        bool isTsv = records[0].Contains('\t');
        for (int idx = 0; idx < records.Count; idx++)
        {
            var fields = isTsv
                ? records[idx].Split('\t').Select(f => f.Trim()).ToList()
                : ParseCsvLine(records[idx]);

            // Skip optional spreadsheet title banner row (single-column title)
            if (idx == 0 && fields.Count == 1 && fields[0].Contains("MăngJP", StringComparison.OrdinalIgnoreCase))
                continue;

            if (fields.Count < 2)
                continue;

            // Skip header row (English or Vietnamese)
            if (idx <= 1 && IsHeaderRow(fields))
                continue;

            if (fields.Count >= 6 && (fields.Count >= 9 || IsCategoryLike(fields[1]) || IsTypeLike(fields[2])))
            {
                // Full MăngJP CSV format: DeckTitle,Category,Type,Term,Reading,Meaning,ExampleJp,ExampleVi,Note
                string? deckTitle = string.IsNullOrWhiteSpace(fields[0]) ? null : fields[0];
                var cat = ParseCategory(fields.ElementAtOrDefault(1));
                var type = ParseItemType(fields.ElementAtOrDefault(2));
                var item = new StudyItem
                {
                    Type = type,
                    Term = fields.ElementAtOrDefault(3) ?? string.Empty,
                    Reading = fields.ElementAtOrDefault(4) ?? string.Empty,
                    Meaning = fields.ElementAtOrDefault(5) ?? string.Empty,
                    ExampleJp = fields.ElementAtOrDefault(6) ?? string.Empty,
                    ExampleVi = fields.ElementAtOrDefault(7) ?? string.Empty,
                    Note = fields.ElementAtOrDefault(8) ?? string.Empty
                };
                if (!string.IsNullOrWhiteSpace(item.Term) || !string.IsNullOrWhiteSpace(item.Meaning))
                    rows.Add(new ImportedCardRow(deckTitle, cat, item));
            }
            else if (fields.Count >= 3)
            {
                // Anki / simple format: Term, Reading, Meaning [, ExampleJp, ExampleVi, Note, DeckTitle]
                string? deckTitle = string.IsNullOrWhiteSpace(fields.ElementAtOrDefault(6)) ? null : fields[6];
                var item = new StudyItem
                {
                    Type = StudyItemType.Vocabulary,
                    Term = fields[0],
                    Reading = fields[1],
                    Meaning = fields[2],
                    ExampleJp = fields.ElementAtOrDefault(3) ?? string.Empty,
                    ExampleVi = fields.ElementAtOrDefault(4) ?? string.Empty,
                    Note = fields.ElementAtOrDefault(5) ?? string.Empty
                };
                if (!string.IsNullOrWhiteSpace(item.Term) || !string.IsNullOrWhiteSpace(item.Meaning))
                    rows.Add(new ImportedCardRow(deckTitle, DeckCategory.Vocabulary, item));
            }
            else
            {
                var item = new StudyItem
                {
                    Type = StudyItemType.Vocabulary,
                    Term = fields[0],
                    Meaning = fields[1]
                };
                if (!string.IsNullOrWhiteSpace(item.Term) || !string.IsNullOrWhiteSpace(item.Meaning))
                    rows.Add(new ImportedCardRow(null, DeckCategory.Vocabulary, item));
            }
        }

        return rows;
    }

    public static MangJpDatabase? ImportBackupJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        return JsonSerializer.Deserialize<MangJpDatabase>(json, BackupJsonOptions);
    }

    private static string EscapeCsvField(string? value)
    {
        string v = value ?? string.Empty;
        if (v.Contains('"') || v.Contains(',') || v.Contains('\n') || v.Contains('\r'))
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        return v;
    }

    private static string CleanTsvField(string? value) =>
        (value ?? string.Empty).Replace('\t', ' ').Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Trim();

    private static List<string> SplitLines(string text)
    {
        var lines = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < text.Length && text[i + 1] == '"')
                {
                    current.Append("\"\"");
                    i++;
                    continue;
                }
                inQuotes = !inQuotes;
                current.Append(c);
            }
            else if ((c == '\r' || c == '\n') && !inQuotes)
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                if (current.Length > 0)
                {
                    lines.Add(current.ToString());
                    current.Clear();
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
            lines.Add(current.ToString());

        return lines;
    }

    private static List<string> ParseCsvLine(string line)
    {
        var fields = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    sb.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                fields.Add(sb.ToString().Trim());
                sb.Clear();
            }
            else
            {
                sb.Append(c);
            }
        }
        fields.Add(sb.ToString().Trim());
        return fields;
    }

    private static bool IsHeaderRow(List<string> fields)
    {
        string first = fields[0].Trim().ToLowerInvariant();
        return first is "decktitle" or "term" or "từ" or "từ vựng" or "từ / ngữ pháp" or "bộ thẻ";
    }

    private static bool IsCategoryLike(string? s) =>
        Enum.TryParse<DeckCategory>(s, true, out _) ||
        s?.Trim().ToLowerInvariant() is "từ vựng" or "ngữ pháp" or "kanji" or "khác";

    private static bool IsTypeLike(string? s) =>
        Enum.TryParse<StudyItemType>(s, true, out _) ||
        s?.Trim().ToLowerInvariant() is "từ vựng" or "ngữ pháp" or "ghi chú";

    private static DeckCategory ParseCategory(string? s) => s?.Trim().ToLowerInvariant() switch
    {
        "grammar" or "ngữ pháp" => DeckCategory.Grammar,
        "kanji" => DeckCategory.Kanji,
        "other" or "khác" => DeckCategory.Other,
        _ => Enum.TryParse<DeckCategory>(s, true, out var c) ? c : DeckCategory.Vocabulary
    };

    private static StudyItemType ParseItemType(string? s) => s?.Trim().ToLowerInvariant() switch
    {
        "grammar" or "ngữ pháp" => StudyItemType.Grammar,
        "note" or "ghi chú" => StudyItemType.Note,
        _ => Enum.TryParse<StudyItemType>(s, true, out var t) ? t : StudyItemType.Vocabulary
    };
}
