using System.Diagnostics;
using MangJP.Core.Models;
using MangJP.Core.Services;

int passed = 0;

void Assert(bool condition, string name)
{
    if (!condition)
        throw new Exception($"FAILED: {name}");
    passed++;
    Console.WriteLine($"  [PASS] {name}");
}

Console.WriteLine("=== MangJP Core Tests ===");

// 1. SRS Engine: Again -> Forgotten, Good -> Learning -> Mastered
var now = new DateTime(2026, 12, 12, 10, 0, 0);
var item = new StudyItem { Term = "覚える", Reading = "おぼえる", Meaning = "ghi nhớ" };

SpacedRepetitionEngine.ApplyReview(item, ReviewRating.Again, now);
Assert(item.Status == MasteryStatus.Forgotten, "Again sets status to Forgotten");
Assert(item.NextReviewAt == now.AddMinutes(10), "Again schedules +10 minutes");

SpacedRepetitionEngine.ApplyReview(item, ReviewRating.Good, now);
Assert(item.Status == MasteryStatus.Learning && item.IntervalDays == 1, "First Good sets 1 day");

SpacedRepetitionEngine.ApplyReview(item, ReviewRating.Good, now.AddDays(1));
Assert(item.IntervalDays == 3, "Second Good sets 3 days");

SpacedRepetitionEngine.ApplyReview(item, ReviewRating.Easy, now.AddDays(4));
Assert(item.IntervalDays >= 7 && item.Status == MasteryStatus.Mastered, "Third Easy graduates to Mastered");

// 2. Smart Review Queue prioritizes Forgotten, then Due, then New
var items = new List<StudyItem>
{
    new() { Term = "new1", Status = MasteryStatus.New, CreatedAt = now },
    new() { Term = "due1", Status = MasteryStatus.Learning, NextReviewAt = now.AddMinutes(-30) },
    new() { Term = "forgot1", Status = MasteryStatus.Forgotten, NextReviewAt = now.AddMinutes(-5) },
    new() { Term = "future1", Status = MasteryStatus.Mastered, NextReviewAt = now.AddDays(5) }
};
var queue = SpacedRepetitionEngine.BuildSmartReviewQueue(items, now);
Assert(queue.Count == 3, "Smart queue excludes future mastered item");
Assert(queue[0].Term == "forgot1" && queue[1].Term == "due1" && queue[2].Term == "new1",
    "Smart queue orders Forgotten -> Due -> New");

// 3. QuizEngine MultipleChoice & Written
var mc = QuizEngine.BuildMultipleChoice(item, items);
Assert(mc.Options.Count == 4 && mc.Options[mc.CorrectIndex] == "ghi nhớ", "MC builds 4 options with correct index");
Assert(QuizEngine.CheckWrittenAnswer(item, "おぼえる"), "Written accepts hiragana reading");
Assert(QuizEngine.CheckWrittenAnswer(item, "覚える"), "Written accepts kanji term");
Assert(!QuizEngine.CheckWrittenAnswer(item, "たべる"), "Written rejects wrong word");

// 4. Gemini JSON parser
string fakeGeminiResponse = """
{
  "candidates": [
    {
      "content": {
        "parts": [
          {
            "text": "```json\n{\"deckTitle\":\"N3 Ngày 1\",\"items\":[{\"type\":\"Vocabulary\",\"term\":\"約束\",\"reading\":\"やくそく\",\"meaning\":\"lời hứa\",\"exampleJp\":\"約束を守る。\",\"exampleVi\":\"Giữ lời hứa.\",\"note\":\"Danh từ\"}]}\n```"
          }
        ]
      }
    }
  ]
}
""";
var parsed = GeminiParserService.ParseGeminiApiResponse(fakeGeminiResponse);
Assert(parsed.Success && parsed.DeckTitle == "N3 Ngày 1" && parsed.Items.Count == 1, "Gemini response parser strips fences and extracts items");
Assert(parsed.Items[0].Term == "約束" && parsed.Items[0].Reading == "やくそく", "Gemini item fields mapped accurately");

// 5. Offline parser & Vietnamese diacritic-insensitive search
var offline = GeminiParserService.ParseOfflineText("食べる - たべる - ăn\n飲む - のむ - uống");
Assert(offline.Success && offline.Items.Count == 2, "Offline parser splits 2 lines");
Assert(VietnameseSearchHelper.MatchesQuery("loi hua", "lời hứa"), "Vietnamese search matches without diacritics");

// 6. MongoDB URI validation
Assert(!DatabaseStore.IsValidMongoUri("mongodb+srv://<db_username>:pass@example.mongodb.net/"), "Mongo URI rejects <db_username> placeholder");
Assert(DatabaseStore.IsValidMongoUri("mongodb+srv://myuser:pass@example.mongodb.net/"), "Mongo URI accepts valid mongodb+srv string");

// 7. JapaneseKanaConverter (Romaji <-> Hiragana <-> Katakana)
Assert(JapaneseKanaConverter.ToHiragana("nihongo") == "にほんご", "Romaji 'nihongo' -> 'にほんご'");
Assert(JapaneseKanaConverter.ToKatakana("nihongo") == "ニホンゴ", "Romaji 'nihongo' -> 'ニホンゴ'");
Assert(JapaneseKanaConverter.ToHiragana("kitte") == "きって", "Double consonant 'kitte' -> 'きって'");
Assert(JapaneseKanaConverter.ToHiragana("shinkansen") == "しんかんせん", "Compound 'shinkansen' -> 'しんかんせん'");

// 8. GoogleCalendarService time parsing
var (s1, e1) = GoogleCalendarService.ParseStudyTimeRange(new DateTime(2026, 12, 13), "19:30 - 21:00");
Assert(s1 == new DateTime(2026, 12, 13, 19, 30, 0) && e1 == new DateTime(2026, 12, 13, 21, 0, 0), "Parses start and end study time");
var (s2, e2) = GoogleCalendarService.ParseStudyTimeRange(new DateTime(2026, 12, 13), "20:00");
Assert(s2 == new DateTime(2026, 12, 13, 20, 0, 0) && e2 == new DateTime(2026, 12, 13, 21, 30, 0), "Defaults duration to 90m when only start time given");

// 7. Duplicate Word Detection
var existingLib = new List<StudyItem>
{
    new() { Term = "食べる", Reading = "たべる", Meaning = "ăn" },
    new() { Term = "水", Reading = "みず", Meaning = "nước" }
};
var incoming = new List<StudyItem>
{
    new() { Term = " 食べる ", Reading = "たべる", Meaning = "ăn" },
    new() { Term = "飲む", Reading = "のむ", Meaning = "uống" },
    new() { Term = "飲む", Reading = "のむ", Meaning = "uống lại" }
};
var (uniqueRes, dupRes) = StudyItemDeduplicator.FilterDuplicates(incoming, existingLib);
Assert(uniqueRes.Count == 1 && uniqueRes[0].Term == "飲む", "Filters out existing and in-batch duplicate terms");
Assert(dupRes.Count == 2, "Reports both existing and in-batch duplicates");

// 8. Compact Gemini JSON parser + usageMetadata + AI usage tracking
string compactGeminiResponse = """
{
  "usageMetadata": { "promptTokenCount": 420, "candidatesTokenCount": 880, "totalTokenCount": 1300 },
  "candidates": [
    {
      "content": {
        "parts": [
          {
            "text": "{\"title\":\"Bảng Hiragana\",\"items\":[{\"t\":\"あ\",\"r\":\"a\",\"m\":\"a\"},{\"k\":\"G\",\"t\":\"〜ている\",\"r\":\"te iru\",\"m\":\"đang ...\"}]}"
          }
        ]
      }
    }
  ]
}
""";
var compactParsed = GeminiParserService.ParseGeminiApiResponse(compactGeminiResponse);
Assert(compactParsed.Success && compactParsed.DeckTitle == "Bảng Hiragana" && compactParsed.Items.Count == 2,
    "Compact Gemini parser handles short keys title/t/r/m/k");
Assert(compactParsed.Items[0].Type == StudyItemType.Vocabulary && compactParsed.Items[1].Type == StudyItemType.Grammar,
    "Compact Gemini parser defaults omitted k to Vocabulary and maps G to Grammar");
Assert(compactParsed.Usage != null && compactParsed.Usage.PromptTokens == 420 && compactParsed.Usage.OutputTokens == 880 && compactParsed.Usage.TotalTokens == 1300,
    "Extracts Gemini usageMetadata tokens accurately");

var testSettings = new AppSettings();
testSettings.RecordAiUsage(compactParsed.Usage!, new DateTime(2026, 12, 17));
Assert(testSettings.AiRequestsToday == 1 && testSettings.AiTotalTokensToday == 1300 && testSettings.AiTotalRequestsAllTime == 1,
    "Records daily and all-time AI token usage");
testSettings.EnsureAiUsageDate(new DateTime(2026, 12, 18));
Assert(testSettings.AiRequestsToday == 0 && testSettings.AiTotalTokensToday == 0 && testSettings.AiTotalTokensAllTime == 1300,
    "Rolls over daily AI usage counters on new day while preserving lifetime total");

// 9. Export / Import CSV, Anki TSV & JSON Backup
var exportDecks = new List<StudyDeck>
{
    new() { Id = "d1", Title = "Tuần 1", Category = DeckCategory.Kanji }
};
var exportItems = new List<StudyItem>
{
    new() { DeckId = "d1", Type = StudyItemType.Vocabulary, Term = "駐車", Reading = "ちゅうしゃ", Meaning = "đỗ xe", ExampleJp = "ここに駐車する。", ExampleVi = "Đỗ xe ở đây.", Note = "N3" }
};
string csv = DeckPortabilityService.ExportCsv(exportDecks, exportItems);
var importedCsv = DeckPortabilityService.ImportCsvOrTsv(csv);
Assert(importedCsv.Count == 1 && importedCsv[0].Item.Term == "駐車" && importedCsv[0].Category == DeckCategory.Kanji,
    "CSV export/import round-trips deck category and card fields");

string tsv = DeckPortabilityService.ExportAnkiTsv(exportDecks, exportItems);
var importedTsv = DeckPortabilityService.ImportCsvOrTsv(tsv);
Assert(importedTsv.Count == 1 && importedTsv[0].Item.Reading == "ちゅうしゃ" && importedTsv[0].DeckTitle == "Tuần 1",
    "Anki TSV export/import round-trips card fields and deck title");

// 10. StudyAnalyticsService trends, forecast & weak items
var analyticsDb = new MangJpDatabase
{
    Items =
    [
        new StudyItem { Term = "weak1", Status = MasteryStatus.Forgotten, WrongCount = 3, NextReviewAt = DateTime.Now.AddMinutes(-5) },
        new StudyItem { Term = "ok1", Status = MasteryStatus.Mastered, CorrectCount = 5, NextReviewAt = DateTime.Now.AddDays(2) }
    ]
};
SpacedRepetitionEngine.RecordStudyActivity(analyticsDb, DateTime.Today, wasCorrect: true);
var trend = StudyAnalyticsService.BuildDailyTrend(analyticsDb, DateTime.Today, 7);
Assert(trend.Count == 7 && trend[^1].ReviewCount == 1 && trend[^1].AddedCardsCount == 2,
    "Daily trend tracks reviews and newly added cards");
var forecast = StudyAnalyticsService.BuildDueForecast(analyticsDb.Items, DateTime.Now, 7);
Assert(forecast.Count == 7 && forecast[0].DueCount == 1 && forecast[2].DueCount == 1,
    "Due forecast counts today due + upcoming scheduled reviews");
var weakSelected = StudyAnalyticsService.SelectWeakItems(analyticsDb.Items, 5);
Assert(weakSelected.First().Term == "weak1", "Weak item selector prioritizes forgotten/high-wrong items");

// 11. Built-in Admin authentication
Assert(AuthService.VerifyBuiltInAdmin("admin", "Support@jpmd"), "Built-in admin credentials verify accurately");
Assert(!AuthService.VerifyBuiltInAdmin("admin", "wrongpass"), "Built-in admin rejects invalid password");
var tempAuth = new AuthService(new DatabaseStore());
var regAdmin = tempAuth.Register("admin", "Fake Admin", "fake@example.com", "123456");
Assert(!regAdmin.Success, "Register blocks reserved 'admin' username");

// 12. Kanji analysis extraction & JSON parser
var extractedKanji = GeminiParserService.ExtractUniqueKanji("駐車場です (ちゅうしゃじょう) 場");
Assert(extractedKanji.Count == 3 && extractedKanji[0] == "駐" && extractedKanji[1] == "車" && extractedKanji[2] == "場",
    "Extracts unique Kanji characters ignoring kana/latin");
var kanjiJson = """
```json
{"hv":"TRƯỜNG","m":"nơi chốn, bãi","on":"ジョウ","kun":"ば","rad":"土 (thổ - đất)","st":"12 nét · N4","mn":"Đất (土) mở rộng dưới mặt trời (易) thành bãi.","ex":[{"w":"駐車場","r":"ちゅうしゃじょう","m":"bãi đỗ xe"}]}
```
""";
var parsedKanji = GeminiParserService.ParseKanjiAnalysisJson("場", kanjiJson);
Assert(parsedKanji != null && parsedKanji.SinoVietnamese == "TRƯỜNG" && parsedKanji.OnYomi == "ジョウ" && parsedKanji.Compounds.Count == 1,
    "Parses Kanji analysis JSON schema accurately");

// 13. Pomodoro session tracking & rollover
var pomoSettings = new AppSettings();
var day1 = new DateTime(2026, 12, 19);
pomoSettings.RecordPomodoroSession(day1);
pomoSettings.RecordPomodoroSession(day1);
Assert(pomoSettings.PomodoroSessionsToday == 2 && pomoSettings.PomodoroTotalSessionsAllTime == 2,
    "Records daily and total Pomodoro sessions");
pomoSettings.EnsurePomodoroDate(day1.AddDays(1));
Assert(pomoSettings.PomodoroSessionsToday == 0 && pomoSettings.PomodoroTotalSessionsAllTime == 2,
    "Rolls over daily Pomodoro count on new day while keeping lifetime total");

// 14. Import templates round-trip
var csvTplRows = DeckPortabilityService.ImportCsvOrTsv(DeckPortabilityService.GenerateCsvTemplate());
Assert(csvTplRows.Count == 3 && csvTplRows[0].Item.Term == "食べる" && csvTplRows[1].Item.Type == StudyItemType.Grammar && csvTplRows[2].Category == DeckCategory.Kanji,
    "CSV template parses cleanly into 3 sample cards");
var tsvTplRows = DeckPortabilityService.ImportCsvOrTsv(DeckPortabilityService.GenerateAnkiTsvTemplate());
Assert(tsvTplRows.Count == 2 && tsvTplRows[0].Item.Term == "食べる" && tsvTplRows[0].DeckTitle == "Bài 1 - Từ vựng",
    "Anki TSV template parses cleanly into 2 sample cards");
var xlsxBytes = ExcelTemplateService.GenerateXlsxTemplate();
var xlsxTplRows = ExcelTemplateService.ImportXlsx(xlsxBytes);
Assert(xlsxBytes.Length > 2000 && xlsxTplRows.Count == 3 && xlsxTplRows[0].Item.Term == "食べる" && xlsxTplRows[1].Item.Type == StudyItemType.Grammar && xlsxTplRows[2].Category == DeckCategory.Kanji,
    "XLSX template generates valid workbook and round-trips 3 sample cards");
Assert(DatabaseStore.IsValidMongoUri(DatabaseStore.GetEmbeddedMongoConnectionString()),
    "Embedded encrypted MongoDB URI decodes to a valid URI");

// 15. GitHub Releases update checker
Assert(AppUpdateService.IsNewerVersion("MDJP_Ver_1.12.9", "v1.12.10") &&
       !AppUpdateService.IsNewerVersion("MDJP_Ver_1.12.9", "v1.12.9") &&
       !AppUpdateService.IsNewerVersion("MDJP_Ver_1.12.9", "v1.12.8"),
    "Version comparison handles MDJP_Ver_ and v prefixes accurately");
string fakeReleaseJson = """
{
  "tag_name": "v1.12.10",
  "name": "MăngJP v1.12.10",
  "body": "Tính năng mới: tự động kiểm tra cập nhật",
  "html_url": "https://github.com/minhdangfptu/MangJP/releases/tag/v1.12.10",
  "draft": false,
  "prerelease": false,
  "assets": [
    { "name": "MangJP-Installer.exe", "browser_download_url": "https://example.com/MangJP-Installer.exe", "size": 3326145 }
  ]
}
""";
var parsedUpdate = AppUpdateService.ParseLatestReleaseJson(fakeReleaseJson, "MDJP_Ver_1.12.9");
Assert(parsedUpdate != null && parsedUpdate.LatestVersion == "1.12.10" && parsedUpdate.InstallerDownloadUrl == "https://example.com/MangJP-Installer.exe",
    "Parses GitHub latest release JSON and detects MangJP-Installer.exe asset");
Assert(AppUpdateService.ParseLatestReleaseJson(fakeReleaseJson, "MDJP_Ver_1.12.10") == null,
    "Returns null when current version matches latest release");

// 16. Reading normalization: Kanji terms must use Hiragana/Katakana, Kana terms keep Romaji
Assert(GeminiParserService.NormalizeReadingForTerm("生意気な", "namaikina") == "なまいきな",
    "Kanji term converts ASCII Romaji reading to Hiragana");
Assert(GeminiParserService.NormalizeReadingForTerm("食べる", "たべる") == "たべる",
    "Kanji term keeps existing Hiragana reading unchanged");
Assert(GeminiParserService.NormalizeReadingForTerm("かわいらしい", "kawairashii") == "kawairashii",
    "Pure Hiragana term preserves Romaji reading");

Console.WriteLine($"\nAll {passed} tests passed!");
