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
Assert(!DatabaseStore.IsValidMongoUri("mongodb+srv://<db_username>:pass@mangjp.ctmojcq.mongodb.net/"), "Mongo URI rejects <db_username> placeholder");
Assert(DatabaseStore.IsValidMongoUri("mongodb+srv://myuser:pass@mangjp.ctmojcq.mongodb.net/"), "Mongo URI accepts valid mongodb+srv string");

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

Console.WriteLine($"\nAll {passed} tests passed!");
