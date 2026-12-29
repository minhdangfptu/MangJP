using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using MangJP.Core.Models;

namespace MangJP.Core.Services;

/// <summary>
/// Generates a styled Excel (.xlsx) import template with dropdown data validation and a Vietnamese Guide tab,
/// and parses .xlsx workbooks back into <see cref="ImportedCardRow"/> records without external NuGet dependencies.
/// </summary>
public static class ExcelTemplateService
{
    private const string MainSheetName = "Nhập dữ liệu";
    private const string GuideSheetName = "Hướng dẫn";
    private const int ValidationMaxRow = 500;

    private static readonly XNamespace NsMain = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace NsRelDoc = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace NsRelPkg = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace NsCt = "http://schemas.openxmlformats.org/package/2006/content-types";

    private static readonly string[] Headers =
    [
        "Bộ thẻ",
        "Phân loại bộ (*)",
        "Loại thẻ (*)",
        "Từ / Ngữ pháp (*)",
        "Cách đọc (Kana)",
        "Nghĩa tiếng Việt (*)",
        "Ví dụ tiếng Nhật",
        "Nghĩa ví dụ",
        "Ghi chú / Mẹo nhớ"
    ];

    private static readonly double[] MainColWidths = [22, 18, 16, 22, 18, 28, 32, 30, 26];

    private static readonly string[][] SampleRows =
    [
        ["Bài 1 - Từ vựng", "Từ vựng", "Từ vựng", "食べる", "たべる", "ăn", "毎日朝ごはんを食べます。", "Tôi ăn sáng mỗi ngày.", "Động từ nhóm 2"],
        ["Bài 1 - Ngữ pháp", "Ngữ pháp", "Ngữ pháp", "〜てもいい", "てもいい", "được phép làm gì", "写真を撮ってもいいですか。", "Tôi chụp ảnh có được không?", "V-て + もいい"],
        ["Bài 1 - Kanji", "Kanji", "Từ vựng", "水", "スイ / みず", "THỦY — nước", "冷たい水を飲みます。", "Tôi uống nước lạnh.", "MẸO: Dòng nước chảy"]
    ];

    /// <summary>
    /// Generates a ready-to-use Excel (.xlsx) template containing two tabs:
    /// "Nhập dữ liệu" (with styling, sample rows, freeze panes, AutoFilter, and dropdowns)
    /// and "Hướng dẫn" (with step-by-step instructions and column reference).
    /// </summary>
    public static byte[] GenerateXlsxTemplate()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteXml(zip, "[Content_Types].xml", BuildContentTypes());
            WriteXml(zip, "_rels/.rels", BuildRootRels());
            WriteXml(zip, "xl/workbook.xml", BuildWorkbook());
            WriteXml(zip, "xl/_rels/workbook.xml.rels", BuildWorkbookRels());
            WriteXml(zip, "xl/styles.xml", BuildStyles());
            WriteXml(zip, "xl/worksheets/sheet1.xml", BuildMainSheet());
            WriteXml(zip, "xl/worksheets/sheet2.xml", BuildGuideSheet());
        }
        return ms.ToArray();
    }

    /// <summary>
    /// Parses rows from an Excel (.xlsx) workbook ("Nhập dữ liệu" tab if present, otherwise the first worksheet).
    /// </summary>
    public static List<ImportedCardRow> ImportXlsx(byte[] xlsxBytes)
    {
        var results = new List<ImportedCardRow>();
        if (xlsxBytes == null || xlsxBytes.Length == 0)
            return results;

        using var ms = new MemoryStream(xlsxBytes);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);

        var sharedStrings = ReadSharedStrings(zip);
        string? sheetEntryPath = FindMainSheetPath(zip);
        if (sheetEntryPath == null)
            return results;

        var sheetEntry = zip.GetEntry(sheetEntryPath);
        if (sheetEntry == null)
            return results;

        using var sheetStream = sheetEntry.Open();
        var doc = XDocument.Load(sheetStream);
        var rows = doc.Descendants(NsMain + "row").ToList();

        foreach (var rowEl in rows)
        {
            int rowIndex = (int?)rowEl.Attribute("r") ?? 0;
            // Read cells into A..I array (indices 0..8)
            var values = new string[9];
            for (int i = 0; i < values.Length; i++) values[i] = string.Empty;

            bool anyValue = false;
            foreach (var c in rowEl.Elements(NsMain + "c"))
            {
                string? cellRef = c.Attribute("r")?.Value;
                int colIdx = ColumnLetterToIndex(cellRef);
                if (colIdx < 0 || colIdx >= values.Length) continue;

                string text = ExtractCellText(c, sharedStrings).Trim();
                values[colIdx] = text;
                if (!string.IsNullOrWhiteSpace(text))
                    anyValue = true;
            }

            if (!anyValue) continue;

            // Skip banner/instruction/header rows
            if (values[0].Contains("MăngJP", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(values[3]))
                continue;
            if (values[0].Contains("Các cột đánh dấu", StringComparison.OrdinalIgnoreCase) ||
                values[0].StartsWith("💡", StringComparison.Ordinal))
                continue;
            if (IsHeaderRow(values))
                continue;
            if (rowIndex is 1 or 2 or 3 && string.IsNullOrWhiteSpace(values[3]) && string.IsNullOrWhiteSpace(values[5]))
                continue;

            string? deckTitle = string.IsNullOrWhiteSpace(values[0]) ? null : values[0];
            var category = ParseCategory(values[1]);
            var itemType = ParseItemType(values[2]);
            string term = values[3];
            string reading = values[4];
            string meaning = values[5];
            string exampleJp = values[6];
            string exampleVi = values[7];
            string note = values[8];

            if (string.IsNullOrWhiteSpace(term) && string.IsNullOrWhiteSpace(meaning))
                continue;

            results.Add(new ImportedCardRow(
                deckTitle,
                category,
                new StudyItem
                {
                    Type = itemType,
                    Term = term,
                    Reading = reading,
                    Meaning = meaning,
                    ExampleJp = exampleJp,
                    ExampleVi = exampleVi,
                    Note = note
                }));
        }

        return results;
    }

    // ------------------------------------------------------------------------
    // Style indices (must match BuildStyles cellXfs order!)
    // ------------------------------------------------------------------------
    private const int StyleDefault = 0;
    private const int StyleBanner = 1;         // Crimson fill, white bold 14pt, center/left
    private const int StyleNoteBar = 2;        // Soft rose fill, dark rose italic 10pt, wrap
    private const int StyleHeaderReq = 3;      // Crimson fill, white bold 10.5pt, centered, border
    private const int StyleHeaderOpt = 4;      // Slate fill, white bold 10.5pt, centered, border
    private const int StyleSample = 5;         // Soft gray fill, slate italic 10.5pt, border, wrap
    private const int StyleSampleCenter = 6;   // Soft gray fill, slate italic 10.5pt, center, border
    private const int StyleInput = 7;          // White fill, dark 10.5pt, thin border, wrap
    private const int StyleInputCenter = 8;    // White fill, dark 10.5pt, thin border, center
    private const int StyleSectionTitle = 9;   // Soft crimson-tint fill, bold crimson 11.5pt
    private const int StyleGuideBody = 10;     // White fill, dark 10.5pt, border, wrap
    private const int StyleGuideBadgeReq = 11; // Soft rose fill, crimson bold 10pt, center, border
    private const int StyleGuideBadgeOpt = 12; // Soft slate fill, slate bold 10pt, center, border
    private const int StyleTipBox = 13;        // Soft amber fill, dark amber 10pt, border, wrap
    private const int StyleGuideStepNum = 14;  // Soft rose fill, crimson bold 11pt, center, border

    private static XDocument BuildMainSheet()
    {
        var cols = new XElement(NsMain + "cols",
            MainColWidths.Select((w, idx) => new XElement(NsMain + "col",
                new XAttribute("min", idx + 1),
                new XAttribute("max", idx + 1),
                new XAttribute("width", w),
                new XAttribute("customWidth", 1))));

        var sheetData = new XElement(NsMain + "sheetData");

        // Row 1: Title Banner
        sheetData.Add(CreateMergedRow(1, 34, 9,
            "MăngJP — Mẫu nhập dữ liệu thẻ học tiếng Nhật", StyleBanner));

        // Row 2: Quick note bar
        sheetData.Add(CreateMergedRow(2, 24, 9,
            "💡 Cột có dấu (*) là bắt buộc · Bấm mũi tên dropdown ở cột Phân loại bộ & Loại thẻ để chọn · Xoá 3 dòng ví dụ trước khi nhập · Xem chi tiết tại tab \"Hướng dẫn\"",
            StyleNoteBar));

        // Row 3: Column Headers
        var headerRow = new XElement(NsMain + "row",
            new XAttribute("r", 3),
            new XAttribute("ht", 30),
            new XAttribute("customHeight", 1));
        for (int i = 0; i < Headers.Length; i++)
        {
            bool isRequired = i is 1 or 2 or 3 or 5;
            headerRow.Add(CreateStringCell(ColLetter(i) + "3", Headers[i], isRequired ? StyleHeaderReq : StyleHeaderOpt));
        }
        sheetData.Add(headerRow);

        // Rows 4..6: 3 Sample Rows
        for (int s = 0; s < SampleRows.Length; s++)
        {
            int r = 4 + s;
            var rowEl = new XElement(NsMain + "row",
                new XAttribute("r", r),
                new XAttribute("ht", 24),
                new XAttribute("customHeight", 1));
            for (int c = 0; c < Headers.Length; c++)
            {
                int style = c is 1 or 2 ? StyleSampleCenter : StyleSample;
                rowEl.Add(CreateStringCell(ColLetter(c) + r, SampleRows[s][c], style));
            }
            sheetData.Add(rowEl);
        }

        // Rows 7..80: Styled blank input rows (dropdown applies up to row 500)
        for (int r = 7; r <= 80; r++)
        {
            var rowEl = new XElement(NsMain + "row",
                new XAttribute("r", r),
                new XAttribute("ht", 22),
                new XAttribute("customHeight", 1));
            for (int c = 0; c < Headers.Length; c++)
            {
                int style = c is 1 or 2 ? StyleInputCenter : StyleInput;
                rowEl.Add(CreateEmptyCell(ColLetter(c) + r, style));
            }
            sheetData.Add(rowEl);
        }

        var mergeCells = new XElement(NsMain + "mergeCells",
            new XAttribute("count", 2),
            new XElement(NsMain + "mergeCell", new XAttribute("ref", "A1:I1")),
            new XElement(NsMain + "mergeCell", new XAttribute("ref", "A2:I2")));

        var autoFilter = new XElement(NsMain + "autoFilter",
            new XAttribute("ref", $"A3:I{ValidationMaxRow}"));

        // Dropdown Data Validations for Category (B4:B500) and ItemType (C4:C500)
        var dataValidations = new XElement(NsMain + "dataValidations",
            new XAttribute("count", 2),
            new XElement(NsMain + "dataValidation",
                new XAttribute("type", "list"),
                new XAttribute("allowBlank", 1),
                new XAttribute("showInputMessage", 1),
                new XAttribute("showErrorMessage", 1),
                new XAttribute("errorTitle", "Giá trị không hợp lệ"),
                new XAttribute("error", "Vui lòng chọn từ danh sách: Từ vựng, Ngữ pháp, Kanji, Khác."),
                new XAttribute("promptTitle", "Phân loại bộ thẻ"),
                new XAttribute("prompt", "Chọn một trong 4 loại: Từ vựng, Ngữ pháp, Kanji, Khác."),
                new XAttribute("sqref", $"B4:B{ValidationMaxRow}"),
                new XElement(NsMain + "formula1", "\"Từ vựng,Ngữ pháp,Kanji,Khác\"")),
            new XElement(NsMain + "dataValidation",
                new XAttribute("type", "list"),
                new XAttribute("allowBlank", 1),
                new XAttribute("showInputMessage", 1),
                new XAttribute("showErrorMessage", 1),
                new XAttribute("errorTitle", "Giá trị không hợp lệ"),
                new XAttribute("error", "Vui lòng chọn từ danh sách: Từ vựng, Ngữ pháp, Ghi chú."),
                new XAttribute("promptTitle", "Loại thẻ"),
                new XAttribute("prompt", "Chọn một trong 3 loại: Từ vựng, Ngữ pháp, Ghi chú."),
                new XAttribute("sqref", $"C4:C{ValidationMaxRow}"),
                new XElement(NsMain + "formula1", "\"Từ vựng,Ngữ pháp,Ghi chú\"")));

        var sheetViews = new XElement(NsMain + "sheetViews",
            new XElement(NsMain + "sheetView",
                new XAttribute("tabSelected", 1),
                new XAttribute("workbookViewId", 0),
                new XElement(NsMain + "pane",
                    new XAttribute("ySplit", 3),
                    new XAttribute("topLeftCell", "A4"),
                    new XAttribute("activePane", "bottomLeft"),
                    new XAttribute("state", "frozen"))));

        var ws = new XElement(NsMain + "worksheet",
            sheetViews,
            new XElement(NsMain + "sheetFormatPr", new XAttribute("defaultRowHeight", 20)),
            cols,
            sheetData,
            autoFilter,
            mergeCells,
            dataValidations);

        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), ws);
    }

    private static XDocument BuildGuideSheet()
    {
        double[] widths = [24, 15, 32, 48];
        var cols = new XElement(NsMain + "cols",
            widths.Select((w, idx) => new XElement(NsMain + "col",
                new XAttribute("min", idx + 1),
                new XAttribute("max", idx + 1),
                new XAttribute("width", w),
                new XAttribute("customWidth", 1))));

        var sheetData = new XElement(NsMain + "sheetData");
        var merges = new List<string>();

        void AddMergedBanner(int r, double height, string text, int style)
        {
            sheetData.Add(CreateMergedRow(r, height, 4, text, style));
            merges.Add($"A{r}:D{r}");
        }

        // Banner
        AddMergedBanner(1, 34, "📖 Hướng dẫn nhập dữ liệu vào MăngJP", StyleBanner);
        AddMergedBanner(2, 22, "Chỉ cần điền dữ liệu ở tab \"Nhập dữ liệu\", sau đó lưu file (.xlsx) và chọn nhập trực tiếp trong ứng dụng.", StyleNoteBar);

        // Blank spacer
        sheetData.Add(new XElement(NsMain + "row", new XAttribute("r", 3), new XAttribute("ht", 10), new XAttribute("customHeight", 1)));

        // Section 1: Quick steps
        AddMergedBanner(4, 26, "1. Quy trình nhập dữ liệu (4 bước đơn giản)", StyleSectionTitle);
        string[] steps =
        [
            "Chuyển sang tab \"Nhập dữ liệu\" ở góc dưới bên trái Excel.",
            "Xoá 3 dòng ví dụ (dòng 4–6) và nhập danh sách từ vựng / Kanji / ngữ pháp của bạn bắt đầu từ dòng 4.",
            "Ở cột \"Phân loại bộ\" và \"Loại thẻ\", bấm mũi tên dropdown để chọn giá trị đúng (không cần gõ tay).",
            "Lưu file (Ctrl+S, giữ nguyên đuôi .xlsx) → Mở MăngJP → Nhập / Xuất dữ liệu → Chọn tệp để nhập → Chọn file vừa lưu → Bấm \"Nhập dữ liệu vào thư viện\"."
        ];
        for (int i = 0; i < steps.Length; i++)
        {
            int r = 5 + i;
            var rowEl = new XElement(NsMain + "row",
                new XAttribute("r", r),
                new XAttribute("ht", i == 3 ? 34 : 24),
                new XAttribute("customHeight", 1));
            rowEl.Add(CreateStringCell($"A{r}", $"Bước {i + 1}", StyleGuideStepNum));
            rowEl.Add(CreateStringCell($"B{r}", steps[i], StyleGuideBody));
            rowEl.Add(CreateEmptyCell($"C{r}", StyleGuideBody));
            rowEl.Add(CreateEmptyCell($"D{r}", StyleGuideBody));
            sheetData.Add(rowEl);
            merges.Add($"B{r}:D{r}");
        }

        // Blank spacer
        sheetData.Add(new XElement(NsMain + "row", new XAttribute("r", 9), new XAttribute("ht", 12), new XAttribute("customHeight", 1)));

        // Section 2: Column reference
        AddMergedBanner(10, 26, "2. Giải thích chi tiết từng cột", StyleSectionTitle);

        var tblHeader = new XElement(NsMain + "row", new XAttribute("r", 11), new XAttribute("ht", 26), new XAttribute("customHeight", 1));
        tblHeader.Add(CreateStringCell("A11", "Tên cột", StyleHeaderReq));
        tblHeader.Add(CreateStringCell("B11", "Bắt buộc?", StyleHeaderReq));
        tblHeader.Add(CreateStringCell("C11", "Giá trị hợp lệ / Ví dụ", StyleHeaderOpt));
        tblHeader.Add(CreateStringCell("D11", "Mô tả & lưu ý", StyleHeaderOpt));
        sheetData.Add(tblHeader);

        (string col, bool req, string sample, string desc)[] guideRows =
        [
            ("Bộ thẻ", false, "Bài 1 - Từ vựng, N3 Tuần 2...", "Tên bộ thẻ muốn lưu vào. Nếu để trống, MăngJP sẽ hỏi chọn bộ thẻ đích khi nhập."),
            ("Phân loại bộ (*)", true, "Dropdown: Từ vựng / Ngữ pháp / Kanji / Khác", "Phân loại cho bộ thẻ mới. Chọn từ danh sách xổ xuống ở ô B4:B500."),
            ("Loại thẻ (*)", true, "Dropdown: Từ vựng / Ngữ pháp / Ghi chú", "Loại nội dung của từng thẻ. Chọn từ danh sách xổ xuống ở ô C4:C500."),
            ("Từ / Ngữ pháp (*)", true, "食べる · 〜てもいい · 水", "Mặt trước của flashcard (từ tiếng Nhật, chữ Kanji hoặc cấu trúc ngữ pháp)."),
            ("Cách đọc (Kana)", false, "たべる · スイ / みず", "Hiragana/Katakana hoặc âm Hán-Việt/On-Kun. Có thể bật/tắt khi ôn."),
            ("Nghĩa tiếng Việt (*)", true, "ăn · được phép làm gì", "Mặt sau của flashcard — nghĩa chính xác để hệ thống chấm trắc nghiệm."),
            ("Ví dụ tiếng Nhật", false, "毎日朝ごはんを食べます。", "Câu ví dụ ngắn bằng tiếng Nhật có chứa từ/ngữ pháp."),
            ("Nghĩa ví dụ", false, "Tôi ăn sáng mỗi ngày.", "Bản dịch tiếng Việt tương ứng với câu ví dụ."),
            ("Ghi chú / Mẹo nhớ", false, "Động từ nhóm 2 · MẸO: ...", "Ghi chú thêm, cấu trúc chia thể, hoặc câu chuyện mẹo nhớ Kanji.")
        ];

        for (int i = 0; i < guideRows.Length; i++)
        {
            int r = 12 + i;
            var g = guideRows[i];
            var rowEl = new XElement(NsMain + "row", new XAttribute("r", r), new XAttribute("ht", 30), new XAttribute("customHeight", 1));
            rowEl.Add(CreateStringCell($"A{r}", g.col, StyleGuideBody));
            rowEl.Add(CreateStringCell($"B{r}", g.req ? "Bắt buộc" : "Tuỳ chọn", g.req ? StyleGuideBadgeReq : StyleGuideBadgeOpt));
            rowEl.Add(CreateStringCell($"C{r}", g.sample, StyleGuideBody));
            rowEl.Add(CreateStringCell($"D{r}", g.desc, StyleGuideBody));
            sheetData.Add(rowEl);
        }

        // Blank spacer
        sheetData.Add(new XElement(NsMain + "row", new XAttribute("r", 21), new XAttribute("ht", 12), new XAttribute("customHeight", 1)));

        // Section 3: Important tips
        AddMergedBanner(22, 26, "3. Lưu ý quan trọng để tránh lỗi khi nhập", StyleSectionTitle);
        string[] tips =
        [
            "• Không xoá hoặc đổi tên dòng tiêu đề (dòng 3) và giữ nguyên tên tab \"Nhập dữ liệu\".",
            "• Nếu bạn chỉ có Từ và Nghĩa, các cột còn lại (Cách đọc, Ví dụ, Ghi chú...) có thể để trống hoàn toàn.",
            "• MăngJP tự động phát hiện và bỏ qua các từ đã tồn tại trong thư viện (không bị tạo thẻ trùng).",
            "• Nếu mở bằng Google Sheets, bạn vẫn sửa và chọn dropdown bình thường → sau đó tải về dạng Excel (.xlsx) để nhập vào MăngJP.",
            "• Hỗ trợ cả file .xlsx, .csv, .tsv/.txt (Anki) và .json (sao lưu toàn bộ MăngJP)."
        ];
        for (int i = 0; i < tips.Length; i++)
        {
            int r = 23 + i;
            sheetData.Add(CreateMergedRow(r, 24, 4, tips[i], StyleTipBox));
            merges.Add($"A{r}:D{r}");
        }

        var mergeCells = new XElement(NsMain + "mergeCells",
            new XAttribute("count", merges.Count),
            merges.Select(m => new XElement(NsMain + "mergeCell", new XAttribute("ref", m))));

        var ws = new XElement(NsMain + "worksheet",
            new XElement(NsMain + "sheetViews",
                new XElement(NsMain + "sheetView",
                    new XAttribute("showGridLines", 0),
                    new XAttribute("workbookViewId", 0))),
            new XElement(NsMain + "sheetFormatPr", new XAttribute("defaultRowHeight", 20)),
            cols,
            sheetData,
            mergeCells);

        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), ws);
    }

    private static XElement CreateMergedRow(int rowNum, double height, int colCount, string text, int style)
    {
        var rowEl = new XElement(NsMain + "row",
            new XAttribute("r", rowNum),
            new XAttribute("ht", height),
            new XAttribute("customHeight", 1));
        rowEl.Add(CreateStringCell($"A{rowNum}", text, style));
        for (int c = 1; c < colCount; c++)
            rowEl.Add(CreateEmptyCell(ColLetter(c) + rowNum, style));
        return rowEl;
    }

    private static XElement CreateStringCell(string cellRef, string text, int styleIndex) =>
        new(NsMain + "c",
            new XAttribute("r", cellRef),
            new XAttribute("t", "inlineStr"),
            new XAttribute("s", styleIndex),
            new XElement(NsMain + "is",
                new XElement(NsMain + "t",
                    new XAttribute(XNamespace.Xml + "space", "preserve"),
                    text)));

    private static XElement CreateEmptyCell(string cellRef, int styleIndex) =>
        new(NsMain + "c",
            new XAttribute("r", cellRef),
            new XAttribute("s", styleIndex));

    private static XDocument BuildStyles()
    {
        // Helper builders for OpenXML styles
        static XElement Font(double size, string rgb, bool bold = false, bool italic = false)
        {
            var f = new XElement(NsMain + "font");
            if (bold) f.Add(new XElement(NsMain + "b"));
            if (italic) f.Add(new XElement(NsMain + "i"));
            f.Add(new XElement(NsMain + "sz", new XAttribute("val", size)));
            f.Add(new XElement(NsMain + "color", new XAttribute("rgb", rgb)));
            f.Add(new XElement(NsMain + "name", new XAttribute("val", "Segoe UI")));
            return f;
        }

        static XElement SolidFill(string rgb) =>
            new(NsMain + "fill",
                new XElement(NsMain + "patternFill",
                    new XAttribute("patternType", "solid"),
                    new XElement(NsMain + "fgColor", new XAttribute("rgb", rgb)),
                    new XElement(NsMain + "bgColor", new XAttribute("indexed", 64))));

        static XElement Border(string rgb) =>
            new(NsMain + "border",
                new XElement(NsMain + "left", new XAttribute("style", "thin"), new XElement(NsMain + "color", new XAttribute("rgb", rgb))),
                new XElement(NsMain + "right", new XAttribute("style", "thin"), new XElement(NsMain + "color", new XAttribute("rgb", rgb))),
                new XElement(NsMain + "top", new XAttribute("style", "thin"), new XElement(NsMain + "color", new XAttribute("rgb", rgb))),
                new XElement(NsMain + "bottom", new XAttribute("style", "thin"), new XElement(NsMain + "color", new XAttribute("rgb", rgb))),
                new XElement(NsMain + "diagonal"));

        static XElement Xf(int fontId, int fillId, int borderId, string hAlign, string vAlign = "center", bool wrap = true) =>
            new(NsMain + "xf",
                new XAttribute("numFmtId", 0),
                new XAttribute("fontId", fontId),
                new XAttribute("fillId", fillId),
                new XAttribute("borderId", borderId),
                new XAttribute("xfId", 0),
                new XAttribute("applyFont", 1),
                new XAttribute("applyFill", 1),
                new XAttribute("applyBorder", 1),
                new XAttribute("applyAlignment", 1),
                new XElement(NsMain + "alignment",
                    new XAttribute("horizontal", hAlign),
                    new XAttribute("vertical", vAlign),
                    new XAttribute("wrapText", wrap ? 1 : 0)));

        var fonts = new XElement(NsMain + "fonts",
            new XAttribute("count", 9),
            Font(10.5, "FF0F172A"),                   // 0: default dark
            Font(14, "FFFFFFFF", bold: true),         // 1: banner white bold
            Font(9.5, "FF9F1239", italic: true),      // 2: note bar rose italic
            Font(10.5, "FFFFFFFF", bold: true),       // 3: header white bold
            Font(10.5, "FF475569", italic: true),     // 4: sample slate italic
            Font(11.5, "FF9F1239", bold: true),       // 5: section title crimson bold
            Font(9.5, "FFBE123C", bold: true),        // 6: required badge
            Font(9.5, "FF475569", bold: true),        // 7: optional badge
            Font(10, "FF78350F"));                    // 8: tip text amber

        var fills = new XElement(NsMain + "fills",
            new XAttribute("count", 9),
            new XElement(NsMain + "fill", new XElement(NsMain + "patternFill", new XAttribute("patternType", "none"))),    // 0
            new XElement(NsMain + "fill", new XElement(NsMain + "patternFill", new XAttribute("patternType", "gray125"))), // 1
            SolidFill("FFBE123C"), // 2: crimson brand
            SolidFill("FFFFF1F2"), // 3: soft rose
            SolidFill("FF334155"), // 4: slate dark
            SolidFill("FFF8FAFC"), // 5: soft gray zebra
            SolidFill("FFFFFFFF"), // 6: white
            SolidFill("FFF1F5F9"), // 7: soft slate badge
            SolidFill("FFFFFBEB")); // 8: soft amber tip

        var borders = new XElement(NsMain + "borders",
            new XAttribute("count", 4),
            new XElement(NsMain + "border",
                new XElement(NsMain + "left"), new XElement(NsMain + "right"),
                new XElement(NsMain + "top"), new XElement(NsMain + "bottom"),
                new XElement(NsMain + "diagonal")),      // 0: none
            Border("FFE2E8F0"),                          // 1: light gray
            Border("FFCBD5E1"),                          // 2: medium slate
            Border("FFFDE68A"));                         // 3: soft amber

        var cellStyleXfs = new XElement(NsMain + "cellStyleXfs",
            new XAttribute("count", 1),
            new XElement(NsMain + "xf",
                new XAttribute("numFmtId", 0),
                new XAttribute("fontId", 0),
                new XAttribute("fillId", 0),
                new XAttribute("borderId", 0)));

        var cellXfs = new XElement(NsMain + "cellXfs",
            new XAttribute("count", 15),
            Xf(0, 0, 0, "left"),            // 0: StyleDefault
            Xf(1, 2, 0, "left"),            // 1: StyleBanner
            Xf(2, 3, 1, "left"),            // 2: StyleNoteBar
            Xf(3, 2, 2, "center"),          // 3: StyleHeaderReq
            Xf(3, 4, 2, "center"),          // 4: StyleHeaderOpt
            Xf(4, 5, 1, "left"),            // 5: StyleSample
            Xf(4, 5, 1, "center"),          // 6: StyleSampleCenter
            Xf(0, 6, 1, "left"),            // 7: StyleInput
            Xf(0, 6, 1, "center"),          // 8: StyleInputCenter
            Xf(5, 3, 1, "left"),            // 9: StyleSectionTitle
            Xf(0, 6, 1, "left"),            // 10: StyleGuideBody
            Xf(6, 3, 1, "center"),          // 11: StyleGuideBadgeReq
            Xf(7, 7, 1, "center"),          // 12: StyleGuideBadgeOpt
            Xf(8, 8, 3, "left"),            // 13: StyleTipBox
            Xf(6, 3, 1, "center"));         // 14: StyleGuideStepNum

        var root = new XElement(NsMain + "styleSheet", fonts, fills, borders, cellStyleXfs, cellXfs);
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), root);
    }

    private static XDocument BuildWorkbook() =>
        new(new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(NsMain + "workbook",
                new XAttribute(XNamespace.Xmlns + "r", NsRelDoc.NamespaceName),
                new XElement(NsMain + "sheets",
                    new XElement(NsMain + "sheet",
                        new XAttribute("name", MainSheetName),
                        new XAttribute("sheetId", 1),
                        new XAttribute(NsRelDoc + "id", "rId1")),
                    new XElement(NsMain + "sheet",
                        new XAttribute("name", GuideSheetName),
                        new XAttribute("sheetId", 2),
                        new XAttribute(NsRelDoc + "id", "rId2")))));

    private static XDocument BuildWorkbookRels() =>
        new(new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(NsRelPkg + "Relationships",
                new XElement(NsRelPkg + "Relationship",
                    new XAttribute("Id", "rId1"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
                    new XAttribute("Target", "worksheets/sheet1.xml")),
                new XElement(NsRelPkg + "Relationship",
                    new XAttribute("Id", "rId2"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
                    new XAttribute("Target", "worksheets/sheet2.xml")),
                new XElement(NsRelPkg + "Relationship",
                    new XAttribute("Id", "rId3"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"),
                    new XAttribute("Target", "styles.xml"))));

    private static XDocument BuildRootRels() =>
        new(new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(NsRelPkg + "Relationships",
                new XElement(NsRelPkg + "Relationship",
                    new XAttribute("Id", "rId1"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                    new XAttribute("Target", "xl/workbook.xml"))));

    private static XDocument BuildContentTypes() =>
        new(new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(NsCt + "Types",
                new XElement(NsCt + "Default",
                    new XAttribute("Extension", "rels"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(NsCt + "Default",
                    new XAttribute("Extension", "xml"),
                    new XAttribute("ContentType", "application/xml")),
                new XElement(NsCt + "Override",
                    new XAttribute("PartName", "/xl/workbook.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
                new XElement(NsCt + "Override",
                    new XAttribute("PartName", "/xl/worksheets/sheet1.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")),
                new XElement(NsCt + "Override",
                    new XAttribute("PartName", "/xl/worksheets/sheet2.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")),
                new XElement(NsCt + "Override",
                    new XAttribute("PartName", "/xl/styles.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"))));

    private static void WriteXml(ZipArchive zip, string entryPath, XDocument doc)
    {
        var entry = zip.CreateEntry(entryPath, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        doc.Save(writer, SaveOptions.DisableFormatting);
    }

    // ------------------------------------------------------------------------
    // Reader helpers
    // ------------------------------------------------------------------------
    private static List<string> ReadSharedStrings(ZipArchive zip)
    {
        var list = new List<string>();
        var entry = zip.GetEntry("xl/sharedStrings.xml");
        if (entry == null) return list;
        using var s = entry.Open();
        var doc = XDocument.Load(s);
        foreach (var si in doc.Descendants(NsMain + "si"))
        {
            var sb = new StringBuilder();
            foreach (var t in si.Descendants(NsMain + "t"))
                sb.Append(t.Value);
            list.Add(sb.ToString());
        }
        return list;
    }

    private static string? FindMainSheetPath(ZipArchive zip)
    {
        var wbEntry = zip.GetEntry("xl/workbook.xml");
        var relsEntry = zip.GetEntry("xl/_rels/workbook.xml.rels");
        if (wbEntry != null && relsEntry != null)
        {
            using var wbStream = wbEntry.Open();
            var wbDoc = XDocument.Load(wbStream);
            var sheets = wbDoc.Descendants(NsMain + "sheet").ToList();
            if (sheets.Count > 0)
            {
                var targetSheet = sheets.FirstOrDefault(sh =>
                    string.Equals(sh.Attribute("name")?.Value?.Trim(), MainSheetName, StringComparison.OrdinalIgnoreCase))
                    ?? sheets[0];
                string? relId = targetSheet.Attribute(NsRelDoc + "id")?.Value;
                if (!string.IsNullOrEmpty(relId))
                {
                    using var relsStream = relsEntry.Open();
                    var relsDoc = XDocument.Load(relsStream);
                    string? target = relsDoc.Descendants(NsRelPkg + "Relationship")
                        .FirstOrDefault(r => r.Attribute("Id")?.Value == relId)
                        ?.Attribute("Target")?.Value;
                    if (!string.IsNullOrEmpty(target))
                    {
                        target = target.TrimStart('/').Replace('\\', '/');
                        return target.StartsWith("xl/", StringComparison.OrdinalIgnoreCase) ? target : "xl/" + target;
                    }
                }
            }
        }
        return zip.GetEntry("xl/worksheets/sheet1.xml") != null ? "xl/worksheets/sheet1.xml" : null;
    }

    private static string ExtractCellText(XElement c, List<string> sharedStrings)
    {
        string? type = c.Attribute("t")?.Value;
        if (type == "inlineStr")
        {
            var sb = new StringBuilder();
            foreach (var t in c.Descendants(NsMain + "t"))
                sb.Append(t.Value);
            return sb.ToString();
        }
        string raw = c.Element(NsMain + "v")?.Value ?? string.Empty;
        if (type == "s" && int.TryParse(raw, out int idx) && idx >= 0 && idx < sharedStrings.Count)
            return sharedStrings[idx];
        return raw;
    }

    private static int ColumnLetterToIndex(string? cellRef)
    {
        if (string.IsNullOrEmpty(cellRef)) return -1;
        int col = 0;
        foreach (char ch in cellRef)
        {
            if (char.IsLetter(ch))
                col = col * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
            else
                break;
        }
        return col - 1;
    }

    private static string ColLetter(int index)
    {
        var sb = new StringBuilder();
        int n = index + 1;
        while (n > 0)
        {
            n--;
            sb.Insert(0, (char)('A' + (n % 26)));
            n /= 26;
        }
        return sb.ToString();
    }

    private static bool IsHeaderRow(string[] values)
    {
        string first = values[0].Trim().ToLowerInvariant();
        string fourth = values[3].Trim().ToLowerInvariant();
        return first is "bộ thẻ" or "decktitle" or "term" or "từ / ngữ pháp" or "từ"
            || fourth.Contains("từ / ngữ pháp", StringComparison.Ordinal);
    }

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
