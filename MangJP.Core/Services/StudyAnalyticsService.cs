using MangJP.Core.Models;

namespace MangJP.Core.Services;

public sealed record DailyTrendPoint(DateTime Date, int ReviewCount, int CorrectCount, int AddedCardsCount);
public sealed record DueForecastPoint(DateTime Date, int DueCount);

/// <summary>
/// Computes dashboard analytics, daily trends, 7-day SRS forecasts, and weak-card selections.
/// </summary>
public static class StudyAnalyticsService
{
    public static List<DailyTrendPoint> BuildDailyTrend(MangJpDatabase db, DateTime today, int days)
    {
        int count = Math.Clamp(days, 1, 90);
        DateTime startDate = today.Date.AddDays(-(count - 1));

        var logMap = db.StudyLogs
            .Where(l => !string.IsNullOrWhiteSpace(l.Date))
            .GroupBy(l => l.Date)
            .ToDictionary(
                g => g.Key,
                g => (Reviews: g.Sum(x => x.ReviewCount), Correct: g.Sum(x => x.CorrectCount)));

        string todayKey = today.Date.ToString("yyyy-MM-dd");
        if (db.ReviewsTodayDate?.Date == today.Date && db.TotalReviewsToday > 0)
        {
            if (!logMap.TryGetValue(todayKey, out var existing) || existing.Reviews < db.TotalReviewsToday)
                logMap[todayKey] = (db.TotalReviewsToday, existing.Correct);
        }

        var addedByDate = db.Items
            .GroupBy(i => i.CreatedAt.Date)
            .ToDictionary(g => g.Key, g => g.Count());

        var result = new List<DailyTrendPoint>(count);
        for (int i = 0; i < count; i++)
        {
            DateTime d = startDate.AddDays(i);
            string key = d.ToString("yyyy-MM-dd");
            logMap.TryGetValue(key, out var log);
            addedByDate.TryGetValue(d, out int added);
            result.Add(new DailyTrendPoint(d, log.Reviews, log.Correct, added));
        }

        return result;
    }

    public static List<DueForecastPoint> BuildDueForecast(IEnumerable<StudyItem> items, DateTime now, int days = 7)
    {
        int count = Math.Clamp(days, 1, 30);
        DateTime today = now.Date;
        var itemList = items.ToList();
        var result = new List<DueForecastPoint>(count);

        for (int offset = 0; offset < count; offset++)
        {
            DateTime target = today.AddDays(offset);
            int dueCount;
            if (offset == 0)
            {
                dueCount = itemList.Count(i => i.IsDueForReview(now));
            }
            else
            {
                dueCount = itemList.Count(i =>
                    (i.Status == MasteryStatus.Learning || i.Status == MasteryStatus.Mastered)
                    && i.NextReviewAt.HasValue
                    && i.NextReviewAt.Value.Date == target);
            }
            result.Add(new DueForecastPoint(target, dueCount));
        }

        return result;
    }

    public static List<StudyItem> SelectWeakItems(IEnumerable<StudyItem> items, int limit = 20)
    {
        var now = DateTime.Now;
        var list = items.ToList();
        var prioritized = list
            .Where(i => i.IsForgotten || i.WrongCount > 0 || i.IsDueForReview(now))
            .OrderByDescending(i => i.IsForgotten ? 1 : 0)
            .ThenByDescending(i => i.WrongCount - i.CorrectCount)
            .ThenByDescending(i => i.WrongCount)
            .ThenBy(i => i.EaseFactor)
            .Take(limit)
            .ToList();

        if (prioritized.Count > 0)
            return prioritized;

        // Fall back to newest/unmastered cards if user has zero wrong/forgotten items yet
        return list
            .OrderBy(i => i.Status == MasteryStatus.Mastered ? 1 : 0)
            .ThenBy(i => i.EaseFactor)
            .ThenByDescending(i => i.CreatedAt)
            .Take(limit)
            .ToList();
    }
}
