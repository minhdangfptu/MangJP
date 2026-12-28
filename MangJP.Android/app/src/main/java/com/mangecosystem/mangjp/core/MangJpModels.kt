package com.mangecosystem.mangjp.core

import kotlinx.serialization.Serializable
import java.util.UUID

@Serializable
enum class StudyItemType { Vocabulary, Grammar, Note }

@Serializable
enum class DeckCategory { Vocabulary, Grammar, Kanji, Other }

fun DeckCategory.toDisplayName(): String = when (this) {
    DeckCategory.Grammar -> "Ngữ pháp"
    DeckCategory.Kanji -> "Kanji"
    DeckCategory.Other -> "Khác"
    DeckCategory.Vocabulary -> "Từ vựng"
}

@Serializable
data class KanjiCompound(
    val word: String = "",
    val reading: String = "",
    val meaning: String = ""
)

@Serializable
data class KanjiAnalysis(
    val id: String = "",
    val kanji: String = "",
    val sinoVietnamese: String = "",
    val meaning: String = "",
    val onYomi: String = "",
    val kunYomi: String = "",
    val radicals: String = "",
    val strokeInfo: String = "",
    val mnemonic: String = "",
    val compounds: List<KanjiCompound> = emptyList(),
    val updatedAtMillis: Long = System.currentTimeMillis()
)

@Serializable
data class SystemAppConfig(
    val id: String = "global",
    val geminiApiKey: String = "",
    val geminiModel: String = "gemini-3-flash-preview",
    val updatedAtMillis: Long = System.currentTimeMillis(),
    val updatedBy: String = "admin"
)

@Serializable
enum class MasteryStatus { New, Forgotten, Learning, Mastered }

@Serializable
enum class AppThemeMode { System, Light, Dark }

enum class ReviewRating(val value: Int) { Again(0), Hard(1), Good(2), Easy(3) }

@Serializable
data class StudyItem(
    val id: String = UUID.randomUUID().toString().replace("-", ""),
    val userId: String = "",
    val deckId: String = "",
    val type: StudyItemType = StudyItemType.Vocabulary,
    val term: String = "",
    val reading: String = "",
    val meaning: String = "",
    val exampleJp: String = "",
    val exampleVi: String = "",
    val note: String = "",
    val imageUrl: String = "",
    val createdAtMillis: Long = System.currentTimeMillis(),
    val status: MasteryStatus = MasteryStatus.New,
    val repetitions: Int = 0,
    val easeFactor: Double = 2.5,
    val intervalDays: Int = 0,
    val nextReviewAtMillis: Long? = null,
    val lastReviewedAtMillis: Long? = null,
    val correctCount: Int = 0,
    val wrongCount: Int = 0
) {
    val isForgotten: Boolean get() = status == MasteryStatus.Forgotten

    fun isMemorizedDue(nowMillis: Long): Boolean =
        (status == MasteryStatus.Learning || status == MasteryStatus.Mastered) &&
            nextReviewAtMillis != null && nextReviewAtMillis <= nowMillis

    fun isDueForReview(nowMillis: Long): Boolean =
        isForgotten || isMemorizedDue(nowMillis)
}

@Serializable
data class StudyDeck(
    val id: String = UUID.randomUUID().toString().replace("-", ""),
    val userId: String = "",
    val title: String = "",
    val description: String = "",
    val category: DeckCategory = DeckCategory.Vocabulary,
    val createdAtMillis: Long = System.currentTimeMillis(),
    val bestMatchSeconds: Double? = null
)

@Serializable
data class LessonNote(
    val id: String = UUID.randomUUID().toString().replace("-", ""),
    val userId: String = "",
    val studyDateMillis: Long = System.currentTimeMillis(),
    val studyTime: String = "",
    val title: String = "",
    val youtubeLink1: String = "",
    val youtubeLink2: String = "",
    val youtubeLink3: String = "",
    val preparationMaterials: String = "",
    val contentPlainText: String = "",
    val contentXaml: String = "",
    val homework: String = "",
    val nextSessionPlan: String = "",
    val googleEventId: String = "",
    val updatedAtMillis: Long = System.currentTimeMillis()
)

@Serializable
data class AppSettings(
    val geminiApiKey: String = "",
    val geminiModel: String = "gemini-3-flash-preview",
    val mongoConnectionString: String = DEFAULT_MONGO_URI,
    val mongoDatabaseName: String = "HocNhatCungMangJP",
    val themeMode: AppThemeMode = AppThemeMode.System,
    val reminderIntervalMinutes: Int = 30,
    val notificationsEnabled: Boolean = true,
    val hasCompletedOnboarding: Boolean = false,
    val studyTimeReminderEnabled: Boolean = true,
    val studyTimeReminderLeadMinutes: Int = 30,
    val studyTimeReminderTemplate: String = "Sắp đến giờ học \"{title}\" lúc {time} (còn {minutes} phút)! Chuẩn bị: {prep}",
    val googleReminderMinutes: Int = 120,
    val googleClientId: String = "",
    val googleClientSecret: String = "",
    val googleCalendarId: String = "primary",
    val googleCalendarAutoSync: Boolean = true,
    val googleAccessToken: String = "",
    val googleRefreshToken: String = "",
    val currentUserId: String = "",
    val currentUsername: String = "",
    val currentFullName: String = "",
    val currentEmail: String = "",
    val authSkippedAsGuest: Boolean = false,
    val aiUsageDate: String = "",
    val aiRequestsToday: Int = 0,
    val aiTotalTokensToday: Long = 0,
    val aiTotalRequestsAllTime: Int = 0,
    val aiTotalTokensAllTime: Long = 0,
    val pomodoroFocusMinutes: Int = 25,
    val pomodoroShortBreakMinutes: Int = 5,
    val pomodoroLongBreakMinutes: Int = 15,
    val dailyPomodoroGoal: Int = 4,
    val dailyReviewGoal: Int = 30,
    val pomodoroDate: String = "",
    val pomodoroSessionsToday: Int = 0,
    val pomodoroTotalSessionsAllTime: Int = 0
) {
    companion object {
        const val DEFAULT_MONGO_URI = "mongodb+srv://minhdangdinh261004_db_user:mefeU4nc48fNAkU8@mangjp.ctmojcq.mongodb.net/"
        const val ADMIN_USERNAME = "admin"
        const val ADMIN_PASSWORD = "Support@jpmd"
        const val ADMIN_DISPLAY_NAME = "Minh Đặng VNR"
        const val ADMIN_PHONE = "0398826650"
    }
}

@Serializable
data class UserAccount(
    val id: String = UUID.randomUUID().toString().replace("-", ""),
    val username: String = "",
    val fullName: String = "",
    val email: String = "",
    val passwordHash: String = "",
    val createdAtMillis: Long = System.currentTimeMillis()
)

@Serializable
data class MangJpDatabase(
    val decks: List<StudyDeck> = emptyList(),
    val items: List<StudyItem> = emptyList(),
    val lessonNotes: List<LessonNote> = emptyList(),
    val dailyStreak: Int = 0,
    val lastStudyDateMillis: Long? = null,
    val totalReviewsToday: Int = 0,
    val reviewsTodayDateMillis: Long? = null
)
