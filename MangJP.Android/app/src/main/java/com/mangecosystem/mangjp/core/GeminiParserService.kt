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
            return@withContext GeminiParseResult(errorMessage = "Tính năng AI chưa sẵn sàng. Vui lòng kiểm tra mạng hoặc liên hệ Admin.")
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
        if (apiKey.isBlank()) return GeminiParseResult(errorMessage = "Tính năng AI chưa sẵn sàng. Vui lòng kiểm tra mạng hoặc liên hệ Admin.")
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
                val cleanTerm = it.term?.trim().orEmpty()
                val cleanReading = normalizeReadingForTerm(cleanTerm, it.reading?.trim().orEmpty())
                StudyItem(
                    type = parseType(it.type),
                    term = cleanTerm,
                    reading = cleanReading,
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
        appendLine("Quy tắc CÁCH ĐỌC (reading): Nếu term có chứa chữ Kanji, BẮT BUỘC ghi reading bằng Hiragana/Katakana (VD: 生意気な → なまいきな, 食べる → たべる), TUYỆT ĐỐI KHÔNG dùng Romaji hay tiếng Việt. Chỉ khi term thuần Hiragana/Katakana (không có Kanji) mới được phép giữ cách đọc Romaji/như nguồn.")
        appendLine("Quy tắc KANJI: Nếu nguồn là bài học Kanji, BẮT BUỘC trích xuất cả chữ Kanji ĐỨNG MỘT MÌNH thành 1 mục riêng (term=chữ Kanji đơn, reading=âm On/Kun VD 'チュウ / と.める', meaning=âm Hán Việt + nghĩa chính, note=BẮT BUỘC chép đầy đủ câu chuyện/mẹo nhớ 'MẸO:' và bộ thủ 'BỘ:' từ slide/ảnh nếu có — VD: 'Bộ: 廿 NHẬP, 巾 CÂN, 广 NGHIỄM. Mẹo: dưới mái nhà 广 có 20 廿 cái ghế ngồi 席 bằng vải 巾'; chỉ ghi 'Kanji đơn' nếu nguồn không có mẹo/bộ thủ), VÀ trích xuất tất cả từ ghép đi kèm.")
        if (!rawText.isNullOrBlank()) {
            appendLine("\nNội dung người dùng nhập:\n$rawText")
        }
    }

    fun normalizeReadingForTerm(term: String?, reading: String?): String {
        val r = reading?.trim().orEmpty()
        if (term.isNullOrBlank() || r.isBlank()) return r
        val hasKanji = term.any { it in '\u4E00'..'\u9FFF' }
        if (!hasKanji) return r
        val hasKana = r.any { it in '\u3040'..'\u30FF' }
        if (hasKana) return r
        val isPureAscii = r.all { it in 'a'..'z' || it in 'A'..'Z' || it in " -'." }
        if (!isPureAscii) return r
        return JapaneseKanaConverter.toHiragana(r.lowercase()).trim().ifBlank { r }
    }

    private fun parseType(type: String?): StudyItemType = when (type?.trim()?.lowercase()) {
        "grammar", "ngữ pháp" -> StudyItemType.Grammar
        "note", "ghi chú" -> StudyItemType.Note
        else -> StudyItemType.Vocabulary
    }

    fun extractUniqueKanji(text: String?): List<String> {
        if (text.isNullOrBlank()) return emptyList()
        val seen = linkedSetOf<String>()
        for (c in text) {
            if (c in '\u4E00'..'\u9FFF') seen.add(c.toString())
        }
        return seen.toList()
    }

    fun getSpeakableText(term: String?, reading: String?): String {
        if (!reading.isNullOrBlank() && reading.any { it in '\u3040'..'\u30FF' }) {
            return reading.trim()
        }
        return (term ?: "").trim()
    }

    suspend fun analyzeKanji(apiKey: String, model: String, kanji: String): Pair<KanjiAnalysis?, String?> =
        withContext(Dispatchers.IO) {
            val target = kanji.trim()
            if (target.isBlank()) return@withContext null to "Chưa chọn chữ Kanji."
            if (apiKey.isBlank()) return@withContext null to "Chưa có Gemini API Key. Vui lòng liên hệ Admin."

            val prompt = """
                Phân tích chữ Kanji tiếng Nhật: "$target"
                Trả về DUY NHẤT JSON ngắn gọn đúng schema:
                {"hv":"Hán Việt in hoa","m":"Nghĩa tiếng Việt ngắn gọn","on":"Âm On (Katakana, cách bằng ,)","kun":"Âm Kun (Hiragana, cách bằng ,)","rad":"Bộ thủ cấu thành (tên + nghĩa ngắn)","st":"Số nét · JLPT (VD: 8 nét · N4)","mn":"1-2 câu mẹo nhớ dễ thuộc bằng tiếng Việt","ex":[{"w":"từ ghép","r":"hiragana","m":"nghĩa Việt"}]}
                Mảng ex gồm 4 từ ghép thông dụng nhất chứa chữ "$target".
            """.trimIndent()

            val (ok, text, err) = sendGenerateContent(apiKey, model, listOf(prompt to emptyList()), true)
            if (!ok) return@withContext null to err
            val parsed = parseKanjiAnalysisJson(target, text)
            if (parsed == null) null to "Không đọc được JSON phân tích Kanji." else parsed to null
        }

    fun parseKanjiAnalysisJson(kanji: String, rawText: String): KanjiAnalysis? {
        return try {
            val obj = json.parseToJsonElement(stripCodeFences(rawText)).jsonObject
            fun s(key: String) = obj[key]?.jsonPrimitive?.content?.trim().orEmpty()
            val compounds = obj["ex"]?.jsonArray?.mapNotNull { el ->
                val co = el.jsonObject
                val w = co["w"]?.jsonPrimitive?.content?.trim().orEmpty()
                if (w.isBlank()) null
                else KanjiCompound(
                    word = w,
                    reading = co["r"]?.jsonPrimitive?.content?.trim().orEmpty(),
                    meaning = co["m"]?.jsonPrimitive?.content?.trim().orEmpty()
                )
            } ?: emptyList()
            KanjiAnalysis(
                id = kanji.trim(),
                kanji = kanji.trim(),
                sinoVietnamese = s("hv"),
                meaning = s("m"),
                onYomi = s("on"),
                kunYomi = s("kun"),
                radicals = s("rad"),
                strokeInfo = s("st"),
                mnemonic = s("mn"),
                compounds = compounds
            )
        } catch (_: Exception) {
            null
        }
    }

    suspend fun solveExercise(
        apiKey: String,
        model: String,
        rawText: String?,
        images: List<ImageAttachment>,
        focusMode: String? = null
    ): Pair<String?, String?> = withContext(Dispatchers.IO) {
        if (apiKey.isBlank()) return@withContext null to "Chưa có Gemini API Key. Vui lòng liên hệ Admin."
        val validImages = images.filter { it.bytes.isNotEmpty() }
        if (rawText.isNullOrBlank() && validImages.isEmpty()) {
            return@withContext null to "Vui lòng nhập/dán đề bài hoặc chọn ít nhất 1 ảnh."
        }
        val focusLine = if (focusMode.isNullOrBlank()) "" else "Trọng tâm giải: $focusMode."
        val prompt = """
            Giải bài tập tiếng Nhật từ ảnh/văn bản bằng tiếng Việt.
            $focusLine
            QUY TẮC BẮT BUỘC:
            - KHÔNG chào hỏi, KHÔNG mở bài/kết bài. Vào thẳng câu 1.
            - Trình bày CỰC KỲ NGẮN GỌN, đi thẳng vào trọng tâm (KHÔNG dùng markdown ** hay ### hay bảng).
            - Đúng mẫu sau cho mỗi câu:
              Câu 1:
              - Đề: (chép nguyên câu đề bài)
              - Dịch: (dịch nghĩa tiếng Việt ngắn)
              - Đáp án: (ghi rõ đáp án đúng)
              - Giải thích: (tối đa 1–2 câu súc tích; nếu trắc nghiệm nêu nhanh vì sao đáp án kia sai)
            - Cuối bài thêm mục ngắn:
              📌 Cần nhớ:
              - từ (hiragana) - nghĩa ngắn
        """.trimIndent() + if (!rawText.isNullOrBlank()) "\n\nNội dung đề bài:\n${rawText.trim()}" else ""

        val (ok, text, err) = sendGenerateContent(apiKey, model, listOf(prompt to validImages), false)
        if (!ok) null to err else text.trim() to null
    }

    private fun sendGenerateContent(
        apiKey: String,
        model: String,
        promptAndImages: List<Pair<String, List<ImageAttachment>>>,
        jsonMode: Boolean
    ): Triple<Boolean, String, String?> {
        val candidates = listOf(
            model.ifBlank { "gemini-3-flash-preview" }.trim(),
            "gemini-3-flash-preview",
            "gemini-flash-lite-latest",
            "gemini-3.1-flash-lite-preview",
            "gemini-3.5-flash-lite"
        ).distinct()

        var lastErr: String? = null
        for (m in candidates) {
            try {
                val endpoint = "https://generativelanguage.googleapis.com/v1beta/models/$m:generateContent"
                val payload = buildJsonObject {
                    putJsonArray("contents") {
                        addJsonObject {
                            putJsonArray("parts") {
                                promptAndImages.forEach { (txt, imgs) ->
                                    addJsonObject { put("text", txt) }
                                    imgs.forEach { img ->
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
                    }
                    putJsonObject("generationConfig") {
                        put("temperature", 0.2)
                        if (jsonMode) put("responseMimeType", "application/json")
                    }
                }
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
                val respText = (if (code in 200..299) conn.inputStream else conn.errorStream).bufferedReader().readText()
                if (code in 200..299) {
                    val root = json.parseToJsonElement(respText).jsonObject
                    val candidateText = root["candidates"]?.jsonArray?.firstOrNull()?.jsonObject
                        ?.get("content")?.jsonObject?.get("parts")?.jsonArray?.firstOrNull()?.jsonObject
                        ?.get("text")?.jsonPrimitive?.content.orEmpty()
                    if (candidateText.isNotBlank()) return Triple(true, candidateText, null)
                }
                lastErr = "Gemini API ($m) lỗi ($code): ${respText.take(160)}"
                if (code !in listOf(429, 500, 502, 503, 504, 404)) return Triple(false, "", lastErr)
            } catch (e: Exception) {
                lastErr = "Lỗi kết nối ($m): ${e.message}"
            }
        }
        return Triple(false, "", lastErr ?: "Gemini API không phản hồi.")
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
