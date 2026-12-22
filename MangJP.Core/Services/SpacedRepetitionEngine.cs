using MangJP.Core.Models;

namespace MangJP.Core.Services;

public sealed record DueSummary(
    int ForgottenCount,
    int MemorizedDueCount,
    int NewCount,
    int MasteredCount,
    int TotalCount)
{
    public int TotalDueCount => ForgottenCount + MemorizedDueCount;
    public int LearningCount => Math.Max(0, TotalCount - NewCount - MasteredCount - ForgottenCount);
}

public static class SpacedRepetitionEngine
{
    public static void ApplyReview(StudyItem item, ReviewRating rating, DateTime now)
    {
        switch (rating)
        {
            case ReviewRating.Again:
                item.Status = MasteryStatus.Forgotten;
                item.Repetitions = 0;
                item.IntervalDays = 0;
                item.EaseFactor = Math.Max(1.3, item.EaseFactor - 0.2);
                item.NextReviewAt = now.AddMinutes(10);
                item.WrongCount++;
                break;

            case ReviewRating.Hard:
                item.Repetitions = Math.Max(1, item.Repetitions);
                item.IntervalDays = item.IntervalDays <= 0
                    ? 1
                    : Math.Max(1, (int)Math.Round(item.IntervalDays * 1.2));
                item.EaseFactor = Math.Max(1.3, item.EaseFactor - 0.15);
                item.Status = item.IntervalDays >= 7 ? MasteryStatus.Mastered : MasteryStatus.Learning;
                item.NextReviewAt = now.AddDays(item.IntervalDays);
                item.CorrectCount++;
                break;

            case ReviewRating.Good:
                item.Repetitions++;
                item.IntervalDays = item.Repetitions switch
                {
                    1 => 1,
                    2 => 3,
                    _ => Math.Max(1, (int)Math.Round(item.IntervalDays * item.EaseFactor))
                };
                item.Status = item.IntervalDays >= 7 ? MasteryStatus.Mastered : MasteryStatus.Learning;
                item.NextReviewAt = now.AddDays(item.IntervalDays);
                item.CorrectCount++;
                break;

            case ReviewRating.Easy:
                item.Repetitions++;
                item.EaseFactor = Math.Min(3.2, item.EaseFactor + 0.15);
                item.IntervalDays = item.Repetitions switch
                {
                    1 => 3,
                    2 => 6,
                    _ => Math.Max(2, (int)Math.Round(item.IntervalDays * item.EaseFactor * 1.3))
                };
                item.Status = item.IntervalDays >= 7 ? MasteryStatus.Mastered : MasteryStatus.Learning;
                item.NextReviewAt = now.AddDays(item.IntervalDays);
                item.CorrectCount++;
                break;
        }

        item.LastReviewedAt = now;
    }

    public static string PreviewNextIntervalLabel(StudyItem item, ReviewRating rating)
    {
        var clone = new StudyItem
        {
            Status = item.Status,
            Repetitions = item.Repetitions,
            EaseFactor = item.EaseFactor,
            IntervalDays = item.IntervalDays
        };
        var now = DateTime.Now;
        ApplyReview(clone, rating, now);

        if (rating == ReviewRating.Again)
            return "10 phút";
        if (clone.IntervalDays == 1)
            return "1 ngày";
        return $"{clone.IntervalDays} ngày";
    }

    public static DueSummary GetDueSummary(IEnumerable<StudyItem> items, DateTime now)
    {
        int forgotten = 0, memDue = 0, isNew = 0, mastered = 0, total = 0;
        foreach (var item in items)
        {
            total++;
            if (item.IsForgotten) forgotten++;
            if (item.IsMemorizedDue(now)) memDue++;
            if (item.Status == MasteryStatus.New) isNew++;
            if (item.Status == MasteryStatus.Mastered) mastered++;
        }

        return new DueSummary(forgotten, memDue, isNew, mastered, total);
    }

    public static List<StudyItem> BuildSmartReviewQueue(IEnumerable<StudyItem> items, DateTime now)
    {
        var all = items.ToList();
        var forgotten = all.Where(i => i.IsForgotten).OrderBy(i => i.NextReviewAt ?? DateTime.MinValue);
        var due = all.Where(i => i.IsMemorizedDue(now)).OrderBy(i => i.NextReviewAt ?? DateTime.MinValue);
        var fresh = all.Where(i => i.Status == MasteryStatus.New).OrderBy(i => i.CreatedAt);

        return [.. forgotten, .. due, .. fresh];
    }

    public static void RecordStudyActivity(MangJpDatabase db, DateTime now, bool wasCorrect = true)
    {
        var today = now.Date;
        if (db.ReviewsTodayDate?.Date != today)
        {
            db.ReviewsTodayDate = today;
            db.TotalReviewsToday = 0;
        }
        db.TotalReviewsToday++;

        string dateKey = today.ToString("yyyy-MM-dd");
        var dayLog = db.StudyLogs.FirstOrDefault(l => l.Date == dateKey);
        if (dayLog == null)
        {
            dayLog = new StudyDayLog { Date = dateKey };
            db.StudyLogs.Add(dayLog);
        }
        dayLog.ReviewCount++;
        if (wasCorrect)
            dayLog.CorrectCount++;

        if (db.StudyLogs.Count > 120)
        {
            db.StudyLogs = db.StudyLogs
                .OrderByDescending(l => l.Date)
                .Take(90)
                .ToList();
        }

        if (db.LastStudyDate?.Date == today)
            return;

        if (db.LastStudyDate?.Date == today.AddDays(-1))
            db.DailyStreak++;
        else
            db.DailyStreak = 1;

        db.LastStudyDate = today;
    }
}
