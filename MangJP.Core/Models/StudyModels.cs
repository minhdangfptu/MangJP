using System.Text.Json.Serialization;
using MongoDB.Bson.Serialization.Attributes;

namespace MangJP.Core.Models;

public enum StudyItemType
{
    Vocabulary,
    Grammar,
    Note
}

public enum MasteryStatus
{
    New,
    Forgotten,
    Learning,
    Mastered
}

public enum AppThemeMode
{
    System,
    Light,
    Dark
}

public enum ReviewRating
{
    Again = 0,
    Hard = 1,
    Good = 2,
    Easy = 3
}

public enum DeckCategory
{
    Vocabulary = 0,
    Grammar = 1,
    Kanji = 2,
    Other = 3
}

public static class DeckCategoryExtensions
{
    public static string ToDisplayName(this DeckCategory category) => category switch
    {
        DeckCategory.Vocabulary => "Từ vựng",
        DeckCategory.Grammar => "Ngữ pháp",
        DeckCategory.Kanji => "Kanji",
        DeckCategory.Other => "Khác",
        _ => "Từ vựng"
    };
}

public sealed class StudyItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; set; } = string.Empty;
    public string DeckId { get; set; } = string.Empty;
    public StudyItemType Type { get; set; } = StudyItemType.Vocabulary;
    public string Term { get; set; } = string.Empty;
    public string Reading { get; set; } = string.Empty;
    public string Meaning { get; set; } = string.Empty;
    public string ExampleJp { get; set; } = string.Empty;
    public string ExampleVi { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public string ImageUrl { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    // Spaced Repetition (SRS) state
    public MasteryStatus Status { get; set; } = MasteryStatus.New;
    public int Repetitions { get; set; }
    public double EaseFactor { get; set; } = 2.5;
    public int IntervalDays { get; set; }
    public DateTime? NextReviewAt { get; set; }
    public DateTime? LastReviewedAt { get; set; }
    public int CorrectCount { get; set; }
    public int WrongCount { get; set; }

    public bool IsForgotten => Status == MasteryStatus.Forgotten;

    public bool IsMemorizedDue(DateTime now) =>
        (Status == MasteryStatus.Learning || Status == MasteryStatus.Mastered)
        && NextReviewAt.HasValue
        && NextReviewAt.Value <= now;

    public bool IsDueForReview(DateTime now) =>
        IsForgotten || IsMemorizedDue(now);

    [JsonIgnore]
    [BsonIgnore]
    public bool IsDuplicate { get; set; }

    [JsonIgnore]
    [BsonIgnore]
    public string DuplicateSourceInfo { get; set; } = string.Empty;
}

public sealed class StudyDeck
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DeckCategory Category { get; set; } = DeckCategory.Vocabulary;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public double? BestMatchSeconds { get; set; }
}

public sealed class KanjiCompound
{
    public string Word { get; set; } = string.Empty;
    public string Reading { get; set; } = string.Empty;
    public string Meaning { get; set; } = string.Empty;
}

public sealed class KanjiAnalysis
{
    public string Id { get; set; } = string.Empty;
    public string Kanji { get; set; } = string.Empty;
    public string SinoVietnamese { get; set; } = string.Empty;
    public string Meaning { get; set; } = string.Empty;
    public string OnYomi { get; set; } = string.Empty;
    public string KunYomi { get; set; } = string.Empty;
    public string Radicals { get; set; } = string.Empty;
    public string StrokeInfo { get; set; } = string.Empty;
    public string Mnemonic { get; set; } = string.Empty;
    public List<KanjiCompound> Compounds { get; set; } = [];
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class SystemAppConfig
{
    public string Id { get; set; } = "global";
    public string GeminiApiKey { get; set; } = string.Empty;
    public string GeminiModel { get; set; } = "gemini-3-flash-preview";
    public string GoogleSearchApiKey { get; set; } = string.Empty;
    public string GoogleSearchEngineId { get; set; } = string.Empty;
    public string PixabayApiKey { get; set; } = string.Empty;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public string UpdatedBy { get; set; } = "admin";
}

public sealed class AppSettings
{
    public const string DefaultMongoConnectionString = "";

    public string GeminiApiKey { get; set; } = string.Empty;
    public string GeminiModel { get; set; } = "gemini-3-flash-preview";
    public string GoogleSearchApiKey { get; set; } = string.Empty;
    public string GoogleSearchEngineId { get; set; } = string.Empty;
    public string PixabayApiKey { get; set; } = string.Empty;
    public string MongoConnectionString { get; set; } = DefaultMongoConnectionString;
    public string MongoDatabaseName { get; set; } = "HocNhatCungMangJP";
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.System;
    public int ReminderIntervalMinutes { get; set; } = 180;
    public bool NotificationsEnabled { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public bool HasCompletedOnboarding { get; set; } = false;

    // Google Calendar integration
    public string GoogleClientId { get; set; } = string.Empty;
    public string GoogleClientSecret { get; set; } = string.Empty;
    public string GoogleAccessToken { get; set; } = string.Empty;
    public string GoogleRefreshToken { get; set; } = string.Empty;
    public DateTime? GoogleTokenExpiry { get; set; }
    public string GoogleCalendarId { get; set; } = "primary";
    public bool GoogleCalendarAutoSync { get; set; } = true;
    public int GoogleReminderMinutes { get; set; } = 120;

    // Local Windows Study Time Reminder
    public bool StudyTimeReminderEnabled { get; set; } = true;
    public int StudyTimeReminderLeadMinutes { get; set; } = 30;
    public string StudyTimeReminderTemplate { get; set; } = "Sắp đến giờ học \"{title}\" lúc {time} (còn {minutes} phút)! Chuẩn bị: {prep}";

    // Auth Session
    public string CurrentUserId { get; set; } = string.Empty;
    public string CurrentUsername { get; set; } = string.Empty;
    public string CurrentFullName { get; set; } = string.Empty;
    public string CurrentEmail { get; set; } = string.Empty;
    public bool AuthSkippedAsGuest { get; set; } = false;

    // Password Reset Email (Gmail SMTP or Resend)
    public string SmtpEmail { get; set; } = string.Empty;
    public string SmtpAppPassword { get; set; } = string.Empty;
    public string ResendApiKey { get; set; } = string.Empty;

    // Post-install MongoDB sync prompt tracking
    public string LastPromptedMongoVersion { get; set; } = string.Empty;
    public bool MigratedFrom38Flash { get; set; } = false;
    public string ResendFromEmail { get; set; } = "MangJP <onboarding@resend.dev>";

    // AI Usage Tracking (local daily & lifetime stats)
    public string AiUsageDate { get; set; } = string.Empty;
    public int AiRequestsToday { get; set; }
    public long AiPromptTokensToday { get; set; }
    public long AiOutputTokensToday { get; set; }
    public long AiTotalTokensToday { get; set; }
    public int AiTotalRequestsAllTime { get; set; }
    public long AiTotalTokensAllTime { get; set; }

    // Pomodoro Focus Timer & Daily Goals
    public int PomodoroFocusMinutes { get; set; } = 25;
    public int PomodoroShortBreakMinutes { get; set; } = 5;
    public int PomodoroLongBreakMinutes { get; set; } = 15;
    public int DailyPomodoroGoal { get; set; } = 4;
    public int DailyReviewGoal { get; set; } = 30;
    public string PomodoroDate { get; set; } = string.Empty;
    public int PomodoroSessionsToday { get; set; }
    public int PomodoroTotalSessionsAllTime { get; set; }

    public bool EnsurePomodoroDate(DateTime? now = null)
    {
        string todayKey = (now ?? DateTime.Today).ToString("yyyy-MM-dd");
        if (PomodoroDate == todayKey)
            return false;

        PomodoroDate = todayKey;
        PomodoroSessionsToday = 0;
        return true;
    }

    public void RecordPomodoroSession(DateTime? now = null)
    {
        EnsurePomodoroDate(now);
        PomodoroSessionsToday++;
        PomodoroTotalSessionsAllTime++;
    }

    public bool EnsureAiUsageDate(DateTime? now = null)
    {
        string todayKey = (now ?? DateTime.Today).ToString("yyyy-MM-dd");
        if (AiUsageDate == todayKey)
            return false;

        AiUsageDate = todayKey;
        AiRequestsToday = 0;
        AiPromptTokensToday = 0;
        AiOutputTokensToday = 0;
        AiTotalTokensToday = 0;
        return true;
    }

    public void RecordAiUsage(AiTokenUsage usage, DateTime? now = null)
    {
        EnsureAiUsageDate(now);
        int total = usage.TotalTokens > 0 ? usage.TotalTokens : usage.PromptTokens + usage.OutputTokens;
        AiRequestsToday++;
        AiPromptTokensToday += Math.Max(0, usage.PromptTokens);
        AiOutputTokensToday += Math.Max(0, usage.OutputTokens);
        AiTotalTokensToday += Math.Max(0, total);
        AiTotalRequestsAllTime++;
        AiTotalTokensAllTime += Math.Max(0, total);
    }
}

public sealed class AiTokenUsage
{
    public int PromptTokens { get; set; }
    public int OutputTokens { get; set; }
    public int TotalTokens { get; set; }
}

public sealed class UserAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = "User";
    public string ResetOtpHash { get; set; } = string.Empty;
    public DateTime? ResetOtpExpiryUtc { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class SupportTicketItem
{
    [BsonId]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Diagnostics { get; set; } = string.Empty;
    public string Status { get; set; } = "Mới";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class LessonNote
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; set; } = string.Empty;
    public DateTime StudyDate { get; set; } = DateTime.Today;
    public string StudyTime { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string YoutubeLink1 { get; set; } = string.Empty;
    public string YoutubeLink2 { get; set; } = string.Empty;
    public string YoutubeLink3 { get; set; } = string.Empty;
    public string PreparationMaterials { get; set; } = string.Empty;
    public string ContentXaml { get; set; } = string.Empty;
    public string ContentPlainText { get; set; } = string.Empty;
    public string Homework { get; set; } = string.Empty;
    public string NextSessionPlan { get; set; } = string.Empty;
    public string GoogleEventId { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

public sealed class StudyDayLog
{
    public string Date { get; set; } = string.Empty;
    public int ReviewCount { get; set; }
    public int CorrectCount { get; set; }
}

public sealed class MangJpDatabase
{
    public List<StudyDeck> Decks { get; set; } = [];
    public List<StudyItem> Items { get; set; } = [];
    public List<LessonNote> LessonNotes { get; set; } = [];
    public List<StudyDayLog> StudyLogs { get; set; } = [];
    public int DailyStreak { get; set; }
    public DateTime? LastStudyDate { get; set; }
    public int TotalReviewsToday { get; set; }
    public DateTime? ReviewsTodayDate { get; set; }
}
