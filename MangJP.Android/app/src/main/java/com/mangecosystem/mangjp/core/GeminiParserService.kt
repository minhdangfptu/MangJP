package com.mangecosystem.mangjp.core

import android.util.Base64
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.addJsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonArray
import kotlinx.serialization.json.putJsonObject
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

data class ImageAttachment(
    val bytes: ByteArray,
    val mimeType: String = "image/jpeg"
)

data class GeminiParseResult(
    val deckTitle: String = "",
    val items: List<StudyItem> = emptyList(),
    val errorMessage: String? = null
) {
    val success: Boolean get() = errorMessage == null && items.isNotEmpty()
}

object GeminiParserService {
    private val json = Json { ignoreUnknownKeys = true }

    @Serializable
    private data class GeminiDto(val deckTitle: String? = null, val items: List<GeminiItemDto>? = null)

    @Serializable
    private data class GeminiItemDto(
        val type: String? = null,
        val term: String? = null,
        val reading: String? = null,
        val meaning: String? = null,
        val exampleJp: String? = null,
        val exampleVi: String? = null,
        val note: String? = null
    )

    suspend fun parseWithGemini(
        apiKey: String,
        model: String,
        rawText: String?,
        images: List<ImageAttachment>
    ): GeminiParseResult = withContext(Dispatchers.IO) {
        if (apiKey.isBlank()) {
            return@withContext GeminiParseResult(errorMessage = "Chưa cấu hình Gemini API Key trong Cài đặt.")
        }
        val validImages = images.filter { it.bytes.isNotEmpty() }
        if (rawText.isNullOrBlank() && validImages.isEmpty()) {
            return@withContext GeminiParseResult(errorMessage = "Vui lòng nhập nội dung chữ hoặc chọn ảnh để AI phân tích.")
        }

        val safeModel = model.ifBlank { "gemini-3.5-flash-lite" }.trim().let {
            if (it == "gemini-2.5-flash") "gemini-3.5-flash-lite" else it
        }
        val endpoint = "https://generativelanguage.googleapis.com/v1beta/models/$safeModel:generateContent"

        val payload = buildJsonObject {
            putJsonArray("contents") {
                addJsonObject {
                    putJsonArray("parts") {
                        addJsonObject { put("text", buildPrompt(rawText)) }
                        validImages.forEach { img ->
                            addJsonObject {
                                putJsonObject("inlineData") {
                                    put("mimeType", img.mimeType)
                                    put("data", Base64.encodeToString(img.bytes, Base64.NO_WRAP))
                                }
                            }
                        }
                    }
                }
            }
            putJsonObject("generationConfig") {
                put("temperature", 0.2)
                put("responseMimeType", "application/json")
            }
        }

        try {
            val conn = (URL(endpoint).openConnection() as HttpURLConnection).apply {
                requestMethod = "POST"
                connectTimeout = 20_000
                readTimeout = 45_000
                doOutput = true
                setRequestProperty("Content-Type", "application/json; charset=UTF-8")
                setRequestProperty("x-goog-api-key", apiKey.trim())
            }
            conn.outputStream.use { it.write(payload.toString().toByteArray(Charsets.UTF_8)) }

            val code = conn.responseCode
            val stream = if (code in 200..299) conn.inputStream else conn.errorStream
            val respText = stream.bufferedReader().readText()

            if (code !in 200..299) {
                return@withContext GeminiParseResult(errorMessage = "Gemini API lỗi ($code): ${respText.take(180)}")
            }
            parseGeminiApiResponse(respText)
        } catch (e: Exception) {
            GeminiParseResult(errorMessage = "Lỗi kết nối Gemini API: ${e.message}")
        }
    }

    suspend fun convertToKanji(apiKey: String, model: String, items: List<StudyItem>): GeminiParseResult {
        if (apiKey.isBlank()) return GeminiParseResult(errorMessage = "Chưa cấu hình Gemini API Key trong Cài đặt.")
        if (items.isEmpty()) return GeminiParseResult(errorMessage = "Chưa có thẻ nào để chuyển sang Kanji.")
        val sb = StringBuilder("Hãy chuyển các từ/câu tiếng Nhật sau sang dạng Kanji chuẩn, giữ cách đọc Hiragana và nghĩa tiếng Việt:\n")
        items.forEach { sb.append("- term: \"${it.term}\", reading: \"${it.reading}\", meaning: \"${it.meaning}\"\n") }
        return parseWithGemini(apiKey, model, sb.toString(), emptyList())
    }

    fun parseGeminiApiResponse(responseJson: String): GeminiParseResult {
        val root = json.parseToJsonElement(responseJson).jsonObject
        val candidates = root["candidates"]?.jsonArray ?: return GeminiParseResult(errorMessage = "Gemini không trả về kết quả.")
        if (candidates.isEmpty()) return GeminiParseResult(errorMessage = "Gemini không trả về kết quả.")

        val parts = candidates[0].jsonObject["content"]?.jsonObject?.get("parts")?.jsonArray
            ?: return GeminiParseResult(errorMessage = "Phản hồi Gemini trống.")
        val rawText = parts
            .mapNotNull { it as? JsonObject }
            .firstOrNull { part ->
                val isThought = part["thought"]?.jsonPrimitive?.content == "true"
                !isThought && part["text"] != null
            }?.get("text")?.jsonPrimitive?.content
            ?: parts[0].jsonObject["text"]?.jsonPrimitive?.content
            ?: ""
        val cleaned = stripCodeFences(rawText)

        val dto = json.decodeFromString<GeminiDto>(cleaned)
        val parsedItems = (dto.items ?: emptyList())
            .filter { !it.term.isNullOrBlank() || !it.meaning.isNullOrBlank() }
            .map {
                StudyItem(
                    type = parseType(it.type),
                    term = it.term?.trim().orEmpty(),
                    reading = it.reading?.trim().orEmpty(),
                    meaning = it.meaning?.trim().orEmpty(),
                    exampleJp = it.exampleJp?.trim().orEmpty(),
                    exampleVi = it.exampleVi?.trim().orEmpty(),
                    note = it.note?.trim().orEmpty()
                )
            }

        if (parsedItems.isEmpty()) return GeminiParseResult(errorMessage = "Không trích xuất được từ vựng nào.")
        val today = SimpleDateFormat("dd/MM", Locale.getDefault()).format(Date())
        return GeminiParseResult(
            deckTitle = dto.deckTitle?.trim().takeIf { !it.isNullOrBlank() } ?: "Bài học $today",
            items = parsedItems
        )
    }

    fun parseOfflineText(rawText: String): GeminiParseResult {
        val items = mutableListOf<StudyItem>()
        for (line in rawText.lines().map { it.trim() }.filter { it.isNotBlank() && !it.startsWith("#") && !it.startsWith("//") }) {
            val parts = line.split("\t", " - ", " – ", " | ", ": ").map { it.trim() }
            when {
                parts.size >= 3 -> items.add(
                    StudyItem(term = parts[0], reading = parts[1], meaning = parts[2], note = parts.getOrElse(3) { "" })
                )
                parts.size == 2 -> items.add(
                    StudyItem(term = parts[0], reading = parts[0], meaning = parts[1])
                )
            }
        }
        val today = SimpleDateFormat("dd/MM", Locale.getDefault()).format(Date())
        return if (items.isNotEmpty()) {
            GeminiParseResult(deckTitle = "Nhập nhanh $today", items = items)
        } else {
            GeminiParseResult(errorMessage = "Không nhận diện được định dạng. Hãy dùng Gemini AI hoặc 'Từ - Cách đọc - Nghĩa'.")
        }
    }

    private fun buildPrompt(rawText: String?): String = buildString {
        appendLine("Bạn là trợ lý học tiếng Nhật thông minh cho người Việt.")
        appendLine("Hãy phân tích văn bản/ảnh và trả về DUY NHẤT JSON hợp lệ:")
        appendLine("""{"deckTitle":"Tên bộ bài học","items":[{"type":"Vocabulary | Grammar | Note","term":"Từ/Kanji","reading":"Hiragana/Katakana","meaning":"Nghĩa tiếng Việt","exampleJp":"Câu ví dụ JP","exampleVi":"Nghĩa ví dụ","note":"Ghi chú"}]}""")
        if (!rawText.isNullOrBlank()) {
            appendLine("\nNội dung người dùng nhập:\n$rawText")
        }
    }

    private fun parseType(type: String?): StudyItemType = when (type?.trim()?.lowercase()) {
        "grammar", "ngữ pháp" -> StudyItemType.Grammar
        "note", "ghi chú" -> StudyItemType.Note
        else -> StudyItemType.Vocabulary
    }

    private fun stripCodeFences(text: String): String {
        var t = text.trim()
        if (t.startsWith("```")) {
            val nl = t.indexOf('\n')
            if (nl >= 0) t = t.substring(nl + 1)
            if (t.endsWith("```")) t = t.dropLast(3)
        }
        return t.trim()
    }
}
