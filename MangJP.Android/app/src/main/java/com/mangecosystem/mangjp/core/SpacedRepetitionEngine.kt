package com.mangecosystem.mangjp.core

import java.util.Calendar
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

data class DueSummary(
    val forgottenCount: Int,
    val memorizedDueCount: Int,
    val newCount: Int,
    val masteredCount: Int,
    val totalCount: Int
) {
    val totalDueCount: Int get() = forgottenCount + memorizedDueCount
    val learningCount: Int get() = (totalCount - newCount - masteredCount - forgottenCount).coerceAtLeast(0)
}

object SpacedRepetitionEngine {
    private const val DAY_MS = 86_400_000L
    private const val MIN_MS = 60_000L

    fun applyReview(item: StudyItem, rating: ReviewRating, nowMillis: Long = System.currentTimeMillis()): StudyItem {
        return when (rating) {
            ReviewRating.Again -> item.copy(
                status = MasteryStatus.Forgotten,
                repetitions = 0,
                intervalDays = 0,
                easeFactor = max(1.3, item.easeFactor - 0.2),
                nextReviewAtMillis = nowMillis + 10 * MIN_MS,
                wrongCount = item.wrongCount + 1,
                lastReviewedAtMillis = nowMillis
            )
            ReviewRating.Hard -> {
                val interval = if (item.intervalDays <= 0) 1 else max(1, (item.intervalDays * 1.2).roundToInt())
                item.copy(
                    repetitions = max(1, item.repetitions),
                    intervalDays = interval,
                    easeFactor = max(1.3, item.easeFactor - 0.15),
                    status = if (interval >= 7) MasteryStatus.Mastered else MasteryStatus.Learning,
                    nextReviewAtMillis = nowMillis + interval * DAY_MS,
                    correctCount = item.correctCount + 1,
                    lastReviewedAtMillis = nowMillis
                )
            }
            ReviewRating.Good -> {
                val reps = item.repetitions + 1
                val interval = when (reps) {
                    1 -> 1
                    2 -> 3
                    else -> max(1, (item.intervalDays * item.easeFactor).roundToInt())
                }
                item.copy(
                    repetitions = reps,
                    intervalDays = interval,
                    status = if (interval >= 7) MasteryStatus.Mastered else MasteryStatus.Learning,
                    nextReviewAtMillis = nowMillis + interval * DAY_MS,
                    correctCount = item.correctCount + 1,
                    lastReviewedAtMillis = nowMillis
                )
            }
            ReviewRating.Easy -> {
                val reps = item.repetitions + 1
                val ef = min(3.2, item.easeFactor + 0.15)
                val interval = when (reps) {
                    1 -> 3
                    2 -> 6
                    else -> max(2, (item.intervalDays * ef * 1.3).roundToInt())
                }
                item.copy(
                    repetitions = reps,
                    easeFactor = ef,
                    intervalDays = interval,
                    status = if (interval >= 7) MasteryStatus.Mastered else MasteryStatus.Learning,
                    nextReviewAtMillis = nowMillis + interval * DAY_MS,
                    correctCount = item.correctCount + 1,
                    lastReviewedAtMillis = nowMillis
                )
            }
        }
    }

    fun previewIntervalLabel(item: StudyItem, rating: ReviewRating): String {
        if (rating == ReviewRating.Again) return "10 phút"
        val next = applyReview(item, rating, 0L)
        return if (next.intervalDays == 1) "1 ngày" else "${next.intervalDays} ngày"
    }

    fun getDueSummary(items: List<StudyItem>, nowMillis: Long = System.currentTimeMillis()): DueSummary {
        var forgotten = 0
        var memDue = 0
        var isNew = 0
        var mastered = 0
        for (item in items) {
            if (item.isForgotten) forgotten++
            if (item.isMemorizedDue(nowMillis)) memDue++
            if (item.status == MasteryStatus.New) isNew++
            if (item.status == MasteryStatus.Mastered) mastered++
        }
        return DueSummary(forgotten, memDue, isNew, mastered, items.size)
    }

    fun buildSmartReviewQueue(items: List<StudyItem>, nowMillis: Long = System.currentTimeMillis()): List<StudyItem> {
        val forgotten = items.filter { it.isForgotten }.sortedBy { it.nextReviewAtMillis ?: 0L }
        val due = items.filter { it.isMemorizedDue(nowMillis) }.sortedBy { it.nextReviewAtMillis ?: 0L }
        val fresh = items.filter { it.status == MasteryStatus.New }.sortedBy { it.createdAtMillis }
        return forgotten + due + fresh
    }

    fun recordStudyActivity(db: MangJpDatabase, nowMillis: Long = System.currentTimeMillis()): MangJpDatabase {
        val todayStart = startOfDay(nowMillis)
        val sameReviewDay = db.reviewsTodayDateMillis?.let { startOfDay(it) == todayStart } == true
        val reviewsToday = if (sameReviewDay) db.totalReviewsToday + 1 else 1

        val lastDayStart = db.lastStudyDateMillis?.let { startOfDay(it) }
        val newStreak = when {
            lastDayStart == todayStart -> db.dailyStreak
            lastDayStart == todayStart - DAY_MS -> db.dailyStreak + 1
            else -> 1
        }
        return db.copy(
            dailyStreak = newStreak,
            lastStudyDateMillis = todayStart,
            totalReviewsToday = reviewsToday,
            reviewsTodayDateMillis = todayStart
        )
    }

    private fun startOfDay(millis: Long): Long {
        val cal = Calendar.getInstance().apply {
            timeInMillis = millis
            set(Calendar.HOUR_OF_DAY, 0)
            set(Calendar.MINUTE, 0)
            set(Calendar.SECOND, 0)
            set(Calendar.MILLISECOND, 0)
        }
        return cal.timeInMillis
    }
}
