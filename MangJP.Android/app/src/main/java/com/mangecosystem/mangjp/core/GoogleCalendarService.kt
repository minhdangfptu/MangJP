package com.mangecosystem.mangjp.core

import android.content.Context
import android.content.Intent
import android.net.Uri
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import java.io.BufferedReader
import java.io.InputStreamReader
import java.io.OutputStreamWriter
import java.net.HttpURLConnection
import java.net.InetAddress
import java.net.ServerSocket
import java.net.URL
import java.net.URLEncoder
import java.time.Instant
import java.time.LocalDate
import java.time.LocalTime
import java.time.ZoneId
import java.time.ZonedDateTime
import java.time.format.DateTimeFormatter

object GoogleCalendarService {
    private val json = Json { ignoreUnknownKeys = true }
    private const val SCOPE = "https://www.googleapis.com/auth/calendar.events"

    fun isConnected(settings: AppSettings): Boolean =
        settings.googleRefreshToken.isNotBlank() || settings.googleAccessToken.isNotBlank()

    /**
     * Performs Google OAuth 2.0 Desktop/Loopback flow using a local 127.0.0.1 ServerSocket.
     * Reuses the same Google OAuth Client ID (Desktop App) as the Windows MăngJP app.
     */
    suspend fun connectOAuth(
        context: Context,
        clientId: String,
        clientSecret: String
    ): Result<Pair<String, String>> = withContext(Dispatchers.IO) {
        runCatching {
            val cleanId = clientId.trim()
            val cleanSecret = clientSecret.trim()
            require(cleanId.isNotBlank()) { "Vui lòng nhập Google OAuth Client ID trước." }

            val server = ServerSocket(0, 1, InetAddress.getByName("127.0.0.1")).apply {
                soTimeout = 120_000
            }
            val port = server.localPort
            val redirectUri = "http://127.0.0.1:$port"

            val authUrl = "https://accounts.google.com/o/oauth2/v2/auth?" +
                "client_id=${enc(cleanId)}" +
                "&redirect_uri=${enc(redirectUri)}" +
                "&response_type=code" +
                "&scope=${enc(SCOPE)}" +
                "&access_type=offline" +
                "&prompt=consent"

            withContext(Dispatchers.Main) {
                val intent = Intent(Intent.ACTION_VIEW, Uri.parse(authUrl)).apply {
                    addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                }
                context.startActivity(intent)
            }

            val code = server.use { srv ->
                val socket = srv.accept()
                socket.use { s ->
                    val reader = BufferedReader(InputStreamReader(s.getInputStream()))
                    val requestLine = reader.readLine().orEmpty()
                    val query = requestLine.substringAfter("GET ", "").substringBefore(" HTTP").substringAfter("?", "")
                    val params = query.split("&").mapNotNull { part ->
                        val idx = part.indexOf('=')
                        if (idx > 0) part.substring(0, idx) to java.net.URLDecoder.decode(part.substring(idx + 1), "UTF-8")
                        else null
                    }.toMap()

                    val html = if (params.containsKey("code")) {
                        "<html><body style='font-family:sans-serif;text-align:center;padding:40px'><h2>Ket noi Google Calendar thanh cong!</h2><p>Ban co the quay lai ung dung MangJP.</p></body></html>"
                    } else {
                        "<html><body style='font-family:sans-serif;text-align:center;padding:40px'><h2>Khong the ket noi Google Calendar</h2><p>${params["error"] ?: "Da huy"}</p></body></html>"
                    }
                    val resp = "HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=UTF-8\r\nContent-Length: ${html.toByteArray().size}\r\nConnection: close\r\n\r\n$html"
                    s.getOutputStream().write(resp.toByteArray())
                    s.getOutputStream().flush()

                    params["code"] ?: throw IllegalStateException("Không nhận được mã xác thực từ Google (${params["error"] ?: "cancelled"}).")
                }
            }

            val body = buildString {
                append("code=${enc(code)}")
                append("&client_id=${enc(cleanId)}")
                if (cleanSecret.isNotBlank()) append("&client_secret=${enc(cleanSecret)}")
                append("&redirect_uri=${enc(redirectUri)}")
                append("&grant_type=authorization_code")
            }

            val tokenJson = postForm("https://oauth2.googleapis.com/token", body)
            val obj = json.parseToJsonElement(tokenJson).jsonObject
            val accessToken = obj["access_token"]?.jsonPrimitive?.content.orEmpty()
            val refreshToken = obj["refresh_token"]?.jsonPrimitive?.content.orEmpty()
            if (accessToken.isBlank()) throw IllegalStateException("Google không trả về access_token.")
            accessToken to refreshToken
        }
    }

    suspend fun upsertLessonEvent(
        note: LessonNote,
        settings: AppSettings
    ): Result<Pair<String, String?>> = withContext(Dispatchers.IO) {
        runCatching {
            val token = ensureAccessToken(settings)
                ?: throw IllegalStateException("Chưa kết nối Google Calendar.")
            val calId = enc(settings.googleCalendarId.ifBlank { "primary" }.trim())
            val (startIso, endIso) = buildStartEndIso(note)
            val reminderMinutes = settings.googleReminderMinutes.coerceIn(0, 40320)

            val description = buildString {
                if (note.preparationMaterials.isNotBlank()) append("Tài liệu chuẩn bị: ${note.preparationMaterials}\n")
                if (note.homework.isNotBlank()) append("Bài tập về nhà: ${note.homework}\n")
                if (note.youtubeLink1.isNotBlank()) append("Link 1: ${note.youtubeLink1}\n")
                if (note.youtubeLink2.isNotBlank()) append("Link 2: ${note.youtubeLink2}\n")
                if (note.contentPlainText.isNotBlank()) append("\nGhi chép:\n${note.contentPlainText.take(600)}")
            }.trim()

            val payload = """
                {
                  "summary": ${jsonStr("[MăngJP] " + note.title.ifBlank { "Buổi học tiếng Nhật" })},
                  "description": ${jsonStr(description)},
                  "start": { "dateTime": "$startIso" },
                  "end": { "dateTime": "$endIso" },
                  "reminders": {
                    "useDefault": false,
                    "overrides": [
                      { "method": "popup", "minutes": $reminderMinutes }
                    ]
                  }
                }
            """.trimIndent()

            val isUpdate = note.googleEventId.isNotBlank()
            val url = if (isUpdate) {
                "https://www.googleapis.com/calendar/v3/calendars/$calId/events/${enc(note.googleEventId)}"
            } else {
                "https://www.googleapis.com/calendar/v3/calendars/$calId/events"
            }

            val resp = requestJson(
                urlStr = url,
                method = if (isUpdate) "PUT" else "POST",
                bearerToken = token,
                body = payload
            )
            val eventId = json.parseToJsonElement(resp).jsonObject["id"]?.jsonPrimitive?.content
                ?: note.googleEventId
            eventId to token
        }
    }

    suspend fun deleteLessonEvent(
        googleEventId: String,
        settings: AppSettings
    ) = withContext(Dispatchers.IO) {
        if (googleEventId.isBlank() || !isConnected(settings)) return@withContext
        runCatching {
            val token = ensureAccessToken(settings) ?: return@runCatching
            val calId = enc(settings.googleCalendarId.ifBlank { "primary" }.trim())
            val conn = (URL("https://www.googleapis.com/calendar/v3/calendars/$calId/events/${enc(googleEventId)}").openConnection() as HttpURLConnection).apply {
                requestMethod = "DELETE"
                setRequestProperty("Authorization", "Bearer $token")
                connectTimeout = 8_000
                readTimeout = 8_000
            }
            conn.responseCode
            conn.disconnect()
        }
    }

    fun openQuickCalendarTemplate(context: Context, note: LessonNote) {
        val (startIso, endIso) = buildCompactUtcRange(note)
        val url = "https://calendar.google.com/calendar/render?action=TEMPLATE" +
            "&text=${enc("[MăngJP] " + note.title.ifBlank { "Buổi học tiếng Nhật" })}" +
            "&dates=$startIso/$endIso" +
            "&details=${enc("Chuẩn bị: ${note.preparationMaterials}\nBTVN: ${note.homework}")}"
        runCatching {
            context.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url)).apply {
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            })
        }
    }

    private fun ensureAccessToken(settings: AppSettings): String? {
        if (settings.googleRefreshToken.isNotBlank() && settings.googleClientId.isNotBlank()) {
            val body = buildString {
                append("client_id=${enc(settings.googleClientId.trim())}")
                if (settings.googleClientSecret.isNotBlank()) append("&client_secret=${enc(settings.googleClientSecret.trim())}")
                append("&refresh_token=${enc(settings.googleRefreshToken.trim())}")
                append("&grant_type=refresh_token")
            }
            val resp = runCatching { postForm("https://oauth2.googleapis.com/token", body) }.getOrNull()
            val refreshed = resp?.let {
                runCatching { json.parseToJsonElement(it).jsonObject["access_token"]?.jsonPrimitive?.content }.getOrNull()
            }
            if (!refreshed.isNullOrBlank()) return refreshed
        }
        return settings.googleAccessToken.takeIf { it.isNotBlank() }
    }

    private fun buildStartEndIso(note: LessonNote): Pair<String, String> {
        val zone = ZoneId.systemDefault()
        val date: LocalDate = Instant.ofEpochMilli(note.studyDateMillis).atZone(zone).toLocalDate()
        val (startT, endT) = parseTimeRange(note.studyTime)
        val startZdt = ZonedDateTime.of(date, startT, zone)
        val endZdt = ZonedDateTime.of(date, endT, zone).let {
            if (it.isAfter(startZdt)) it else startZdt.plusMinutes(90)
        }
        val fmt = DateTimeFormatter.ISO_OFFSET_DATE_TIME
        return startZdt.format(fmt) to endZdt.format(fmt)
    }

    private fun buildCompactUtcRange(note: LessonNote): Pair<String, String> {
        val zone = ZoneId.systemDefault()
        val date = Instant.ofEpochMilli(note.studyDateMillis).atZone(zone).toLocalDate()
        val (startT, endT) = parseTimeRange(note.studyTime)
        val startZdt = ZonedDateTime.of(date, startT, zone).withZoneSameInstant(ZoneId.of("UTC"))
        val endZdt = ZonedDateTime.of(date, endT, zone).withZoneSameInstant(ZoneId.of("UTC")).let {
            if (it.isAfter(startZdt)) it else startZdt.plusMinutes(90)
        }
        val fmt = DateTimeFormatter.ofPattern("yyyyMMdd'T'HHmmss'Z'")
        return startZdt.format(fmt) to endZdt.format(fmt)
    }

    private fun parseTimeRange(raw: String): Pair<LocalTime, LocalTime> {
        val matches = Regex("""(\d{1,2})[:h](\d{2})?""").findAll(raw).toList()
        val start = matches.getOrNull(0)?.let {
            val h = it.groupValues[1].toIntOrNull()?.coerceIn(0, 23) ?: 19
            val m = it.groupValues[2].toIntOrNull()?.coerceIn(0, 59) ?: 0
            LocalTime.of(h, m)
        } ?: LocalTime.of(19, 30)
        val end = matches.getOrNull(1)?.let {
            val h = it.groupValues[1].toIntOrNull()?.coerceIn(0, 23) ?: 21
            val m = it.groupValues[2].toIntOrNull()?.coerceIn(0, 59) ?: 0
            LocalTime.of(h, m)
        } ?: start.plusMinutes(90)
        return start to end
    }

    private fun postForm(urlStr: String, body: String): String {
        val conn = (URL(urlStr).openConnection() as HttpURLConnection).apply {
            requestMethod = "POST"
            doOutput = true
            setRequestProperty("Content-Type", "application/x-www-form-urlencoded")
            connectTimeout = 10_000
            readTimeout = 10_000
        }
        OutputStreamWriter(conn.outputStream, Charsets.UTF_8).use { it.write(body) }
        val stream = if (conn.responseCode in 200..299) conn.inputStream else conn.errorStream
        val text = stream.bufferedReader().readText()
        if (conn.responseCode !in 200..299) throw IllegalStateException("HTTP ${conn.responseCode}: $text")
        return text
    }

    private fun requestJson(urlStr: String, method: String, bearerToken: String, body: String): String {
        val conn = (URL(urlStr).openConnection() as HttpURLConnection).apply {
            requestMethod = method
            doOutput = true
            setRequestProperty("Authorization", "Bearer $bearerToken")
            setRequestProperty("Content-Type", "application/json; charset=UTF-8")
            connectTimeout = 10_000
            readTimeout = 10_000
        }
        OutputStreamWriter(conn.outputStream, Charsets.UTF_8).use { it.write(body) }
        val stream = if (conn.responseCode in 200..299) conn.inputStream else conn.errorStream
        val text = stream.bufferedReader().readText()
        if (conn.responseCode !in 200..299) throw IllegalStateException("Google Calendar HTTP ${conn.responseCode}: $text")
        return text
    }

    private fun enc(v: String): String = URLEncoder.encode(v, "UTF-8")

    private fun jsonStr(v: String): String =
        "\"" + v.replace("\\", "\\\\").replace("\"", "\\\"").replace("\n", "\\n").replace("\r", "") + "\""
}
