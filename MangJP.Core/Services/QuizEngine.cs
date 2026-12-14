using MangJP.Core.Models;

namespace MangJP.Core.Services;

public enum QuizQuestionKind
{
    MultipleChoice,
    Written
}

public sealed class MultipleChoiceQuestion
{
    public required StudyItem Item { get; init; }
    public required string Prompt { get; init; }
    public required string SubPrompt { get; init; }
    public required List<string> Options { get; init; }
    public required int CorrectIndex { get; init; }
}

public static class QuizEngine
{
    private static readonly string[] FallbackMeanings =
    [
        "học tập", "làm việc", "nghỉ ngơi", "di chuyển", "suy nghĩ",
        "thời tiết", "cuộc sống", "công việc", "kế hoạch", "kinh nghiệm"
    ];

    public static MultipleChoiceQuestion BuildMultipleChoice(
        StudyItem target,
        IReadOnlyList<StudyItem> pool,
        Random? rng = null)
    {
        rng ??= Random.Shared;

        var distractors = pool
            .Where(x => x.Id != target.Id && !string.Equals(x.Meaning, target.Meaning, StringComparison.OrdinalIgnoreCase))
            .Select(x => x.Meaning.Trim())
            .Where(m => !string.IsNullOrWhiteSpace(m))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(_ => rng.Next())
            .Take(3)
            .ToList();

        foreach (var fb in FallbackMeanings.OrderBy(_ => rng.Next()))
        {
            if (distractors.Count >= 3) break;
            if (!string.Equals(fb, target.Meaning.Trim(), StringComparison.OrdinalIgnoreCase)
                && !distractors.Contains(fb, StringComparer.OrdinalIgnoreCase))
            {
                distractors.Add(fb);
            }
        }

        var options = new List<string>(distractors) { target.Meaning.Trim() };
        // Shuffle options
        for (int i = options.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (options[i], options[j]) = (options[j], options[i]);
        }

        int correctIdx = options.FindIndex(o => string.Equals(o, target.Meaning.Trim(), StringComparison.OrdinalIgnoreCase));

        return new MultipleChoiceQuestion
        {
            Item = target,
            Prompt = target.Term,
            SubPrompt = string.IsNullOrWhiteSpace(target.Reading) || target.Reading == target.Term
                ? string.Empty
                : target.Reading,
            Options = options,
            CorrectIndex = correctIdx
        };
    }

    public static bool CheckWrittenAnswer(StudyItem item, string userAnswer, bool promptIsMeaning = true)
    {
        if (string.IsNullOrWhiteSpace(userAnswer))
            return false;

        string normalizedInput = NormalizeAnswer(userAnswer);

        if (promptIsMeaning)
        {
            // User is shown Vietnamese meaning -> must type Japanese Term or Reading
            string normTerm = NormalizeAnswer(item.Term);
            string normReading = NormalizeAnswer(item.Reading);

            if (!string.IsNullOrEmpty(normTerm) && normalizedInput == normTerm)
                return true;
            if (!string.IsNullOrEmpty(normReading) && normalizedInput == normReading)
                return true;

            // Handle cases like "〜てしまう" where user types "てしまう"
            string strippedTerm = normTerm.TrimStart('〜', '~');
            if (!string.IsNullOrEmpty(strippedTerm) && normalizedInput == strippedTerm)
                return true;

            return false;
        }
        else
        {
            // User is shown Japanese Term -> must type Vietnamese meaning
            var parts = item.Meaning.Split([';', ',', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var part in parts)
            {
                if (NormalizeAnswer(part) == normalizedInput)
                    return true;
            }
            return NormalizeAnswer(item.Meaning) == normalizedInput;
        }
    }

    private static string NormalizeAnswer(string text)
    {
        return text
            .Trim()
            .Replace("　", " ")
            .Replace("  ", " ")
            .ToLowerInvariant();
    }
}
