package com.mangecosystem.mangjp.core

import java.text.Normalizer

data class MultipleChoiceQuestion(
    val item: StudyItem,
    val prompt: String,
    val subPrompt: String,
    val options: List<String>,
    val correctIndex: Int
)

object QuizEngine {
    private val fallbackMeanings = listOf(
        "học tập", "làm việc", "nghỉ ngơi", "di chuyển", "suy nghĩ",
        "thời tiết", "cuộc sống", "công việc", "kế hoạch", "kinh nghiệm"
    )

    fun buildMultipleChoice(target: StudyItem, pool: List<StudyItem>): MultipleChoiceQuestion {
        val distractors = pool
            .filter { it.id != target.id && !it.meaning.equals(target.meaning, ignoreCase = true) }
            .map { it.meaning.trim() }
            .filter { it.isNotBlank() }
            .distinctBy { it.lowercase() }
            .shuffled()
            .take(3)
            .toMutableList()

        for (fb in fallbackMeanings.shuffled()) {
            if (distractors.size >= 3) break
            if (!fb.equals(target.meaning.trim(), ignoreCase = true) &&
                distractors.none { it.equals(fb, ignoreCase = true) }
            ) {
                distractors.add(fb)
            }
        }

        val options = (distractors + target.meaning.trim()).shuffled()
        val correctIdx = options.indexOfFirst { it.equals(target.meaning.trim(), ignoreCase = true) }.coerceAtLeast(0)

        return MultipleChoiceQuestion(
            item = target,
            prompt = target.term,
            subPrompt = if (target.reading.isBlank() || target.reading == target.term) "" else target.reading,
            options = options,
            correctIndex = correctIdx
        )
    }

    fun checkWrittenAnswer(item: StudyItem, userAnswer: String): Boolean {
        val norm = normalize(userAnswer)
        if (norm.isBlank()) return false
        val normTerm = normalize(item.term)
        val normReading = normalize(item.reading)
        val stripped = normTerm.trimStart('〜', '~')
        return (normTerm.isNotEmpty() && norm == normTerm) ||
            (normReading.isNotEmpty() && norm == normReading) ||
            (stripped.isNotEmpty() && norm == stripped)
    }

    private fun normalize(text: String): String =
        text.trim().replace("　", " ").replace("  ", " ").lowercase()
}

object VietnameseSearchHelper {
    private val diacriticRegex = "\\p{InCombiningDiacriticalMarks}+".toRegex()

    fun removeDiacritics(text: String): String {
        if (text.isEmpty()) return ""
        val nfd = Normalizer.normalize(text, Normalizer.Form.NFD)
        return diacriticRegex.replace(nfd, "")
            .replace('đ', 'd')
            .replace('Đ', 'D')
            .lowercase()
    }

    fun matchesQuery(query: String, vararg fields: String?): Boolean {
        val q = query.trim()
        if (q.isEmpty()) return true
        val qNorm = removeDiacritics(q)
        return fields.any { f ->
            !f.isNullOrBlank() && (f.contains(q, ignoreCase = true) || removeDiacritics(f).contains(qNorm))
        }
    }
}
