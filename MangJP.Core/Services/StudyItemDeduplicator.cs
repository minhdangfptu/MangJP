using MangJP.Core.Models;

namespace MangJP.Core.Services;

/// <summary>
/// Scans incoming study items against existing saved items (and within the same batch)
/// to filter out duplicate vocabulary/grammar entries before saving.
/// </summary>
public static class StudyItemDeduplicator
{
    public static string BuildKey(StudyItem item)
    {
        string raw = !string.IsNullOrWhiteSpace(item.Term) ? item.Term : item.Reading;
        return Normalize(raw);
    }

    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        return string.Join(" ", text.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToLowerInvariant();
    }

    public static (List<StudyItem> UniqueItems, List<StudyItem> DuplicateItems) FilterDuplicates(
        IEnumerable<StudyItem> candidates,
        IEnumerable<StudyItem> existingItems)
    {
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var existing in existingItems)
        {
            string k = BuildKey(existing);
            if (k.Length > 0) seenKeys.Add(k);
        }

        var unique = new List<StudyItem>();
        var duplicates = new List<StudyItem>();

        foreach (var item in candidates)
        {
            string key = BuildKey(item);
            if (key.Length > 0 && !seenKeys.Add(key))
            {
                duplicates.Add(item);
                continue;
            }
            unique.Add(item);
        }

        return (unique, duplicates);
    }

    public static (int NewCount, int DupCount) MarkDuplicates(
        IEnumerable<StudyItem> candidates,
        IEnumerable<StudyItem> existingItems,
        IEnumerable<StudyDeck> existingDecks)
    {
        var deckTitleById = existingDecks.ToDictionary(d => d.Id, d => d.Title);
        var existingByKey = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var existing in existingItems)
        {
            string k = BuildKey(existing);
            if (k.Length == 0 || existingByKey.ContainsKey(k)) continue;
            string deckTitle = deckTitleById.TryGetValue(existing.DeckId, out var t) && !string.IsNullOrWhiteSpace(t)
                ? t
                : "Thư viện";
            existingByKey[k] = deckTitle;
        }

        var batchSeen = new HashSet<string>(StringComparer.Ordinal);
        int newCount = 0;
        int dupCount = 0;

        foreach (var item in candidates)
        {
            string key = BuildKey(item);
            if (key.Length > 0 && existingByKey.TryGetValue(key, out string? existingDeck))
            {
                item.IsDuplicate = true;
                item.DuplicateSourceInfo = $"⚠ Trùng: {existingDeck}";
                dupCount++;
            }
            else if (key.Length > 0 && !batchSeen.Add(key))
            {
                item.IsDuplicate = true;
                item.DuplicateSourceInfo = "⚠ Trùng trong danh sách";
                dupCount++;
            }
            else
            {
                item.IsDuplicate = false;
                item.DuplicateSourceInfo = string.Empty;
                newCount++;
            }
        }

        return (newCount, dupCount);
    }
}
