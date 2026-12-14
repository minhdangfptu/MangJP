package com.mangecosystem.mangjp

import com.mangecosystem.mangjp.core.DatabaseStore
import com.mangecosystem.mangjp.core.JapaneseKanaConverter
import com.mangecosystem.mangjp.core.MasteryStatus
import com.mangecosystem.mangjp.core.QuizEngine
import com.mangecosystem.mangjp.core.ReviewRating
import com.mangecosystem.mangjp.core.SpacedRepetitionEngine
import com.mangecosystem.mangjp.core.StudyItem
import com.mangecosystem.mangjp.core.VietnameseSearchHelper
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class MangJpCoreTest {

    @Test
    fun spacedRepetition_againMarksForgotten_goodAdvancesInterval() {
        val now = 1_700_000_000_000L
        val item = StudyItem(term = "覚える", reading = "おぼえる", meaning = "ghi nhớ")

        val forgotten = SpacedRepetitionEngine.applyReview(item, ReviewRating.Again, now)
        assertEquals(MasteryStatus.Forgotten, forgotten.status)
        assertEquals(1, forgotten.wrongCount)

        val good1 = SpacedRepetitionEngine.applyReview(item, ReviewRating.Good, now)
        assertEquals(MasteryStatus.Learning, good1.status)
        assertEquals(1, good1.intervalDays)

        val good2 = SpacedRepetitionEngine.applyReview(good1, ReviewRating.Good, now)
        assertEquals(3, good2.intervalDays)
    }

    @Test
    fun japaneseKanaConverter_convertsRomajiToHiraganaAndKatakana() {
        assertEquals("おぼえる", JapaneseKanaConverter.toHiragana("oboeru"))
        assertEquals("コーヒー", JapaneseKanaConverter.toKatakana("ko-hi-"))
        assertEquals("カタカナ", JapaneseKanaConverter.hiraganaToKatakana("かたかな"))
        assertEquals("ひらがな", JapaneseKanaConverter.katakanaToHiragana("ヒラガナ"))
    }

    @Test
    fun quizEngine_buildsMultipleChoiceAndChecksWrittenAnswer() {
        val items = listOf(
            StudyItem(id = "1", term = "覚える", reading = "おぼえる", meaning = "ghi nhớ, nhớ"),
            StudyItem(id = "2", term = "復習する", reading = "ふくしゅうする", meaning = "ôn tập"),
            StudyItem(id = "3", term = "頑張る", reading = "がんばる", meaning = "cố gắng"),
            StudyItem(id = "4", term = "忘れる", reading = "わすれる", meaning = "quên")
        )
        val mc = QuizEngine.buildMultipleChoice(items[0], items)
        assertEquals(4, mc.options.size)
        assertTrue(mc.options.contains("ghi nhớ, nhớ"))

        assertTrue(QuizEngine.checkWrittenAnswer(items[0], "覚える"))
        assertTrue(QuizEngine.checkWrittenAnswer(items[0], "おぼえる"))
        assertFalse(QuizEngine.checkWrittenAnswer(items[0], "わすれる"))
    }

    @Test
    fun vietnameseSearchHelper_matchesDiacriticInsensitive() {
        assertTrue(VietnameseSearchHelper.matchesQuery("ghi nho", "覚える", "ghi nhớ"))
        assertTrue(VietnameseSearchHelper.matchesQuery("on tap", "復習する", "ôn tập"))
        assertFalse(VietnameseSearchHelper.matchesQuery("sai roi", "覚える", "ghi nhớ"))
    }

    @Test
    fun databaseStore_validatesMongoUri() {
        assertTrue(DatabaseStore.isValidMongoUri("mongodb+srv://user:pass@mangjp.ctmojcq.mongodb.net/"))
        assertFalse(DatabaseStore.isValidMongoUri("mongodb+srv://<db_username>:pass@mangjp.ctmojcq.mongodb.net/"))
        assertFalse(DatabaseStore.isValidMongoUri("https://example.com"))
    }
}
