package com.mangecosystem.mangjp.core

import android.content.Context
import android.util.Log
import com.mongodb.ConnectionString
import com.mongodb.MongoClientSettings
import com.mongodb.client.MongoClient
import com.mongodb.client.MongoClients
import com.mongodb.client.model.ReplaceOptions
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.bson.Document
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.util.Date
import java.util.concurrent.TimeUnit

class DatabaseStore(private val context: Context) {
    private val json = Json {
        prettyPrint = true
        ignoreUnknownKeys = true
        encodeDefaults = true
    }

    private val dbFile: File get() = File(context.filesDir, "database.json")
    private val settingsFile: File get() = File(context.filesDir, "settings.json")

    @Volatile
    var isCloudConnected: Boolean = false
        private set

    @Volatile
    var lastSyncMessage: String = "💾 Cục bộ"
        private set

    companion object {
        private val clientLock = Any()
        private var cachedClient: MongoClient? = null
        private var cachedUri: String? = null

        private const val EMBEDDED_URI_KEY_B64 = "hRbOTQ1ePvmlsg5gCBNLxXQ3lZgYnxd2C1F3b4eFST8="
        private const val EMBEDDED_URI_IV_B64 = "9rREr6dW5pLOUMzVlkgdIQ=="
        private const val EMBEDDED_URI_CIPHER_B64 = "XzHAoDurNCcFgTPda9bzqvNhleLmd+v6gngSz6Zl8dT8HDGw1znbfF3EmKQrWE05yHKNBLVgkbGNjqNg7pNxEY2owQMxxdFT+rgn3PYlbCPKeIMsfpHRKFhUrCfBXl5e"

        fun getEmbeddedMongoUri(): String {
            return try {
                val key = android.util.Base64.decode(EMBEDDED_URI_KEY_B64, android.util.Base64.DEFAULT)
                val iv = android.util.Base64.decode(EMBEDDED_URI_IV_B64, android.util.Base64.DEFAULT)
                val cipherBytes = android.util.Base64.decode(EMBEDDED_URI_CIPHER_B64, android.util.Base64.DEFAULT)
                val cipher = javax.crypto.Cipher.getInstance("AES/CBC/PKCS5Padding")
                cipher.init(
                    javax.crypto.Cipher.DECRYPT_MODE,
                    javax.crypto.spec.SecretKeySpec(key, "AES"),
                    javax.crypto.spec.IvParameterSpec(iv)
                )
                val uri = String(cipher.doFinal(cipherBytes), Charsets.UTF_8).trim()
                if (isValidMongoUri(uri)) uri else ""
            } catch (_: Exception) {
                ""
            }
        }

        fun isValidMongoUri(uri: String?): Boolean {
            if (uri.isNullOrBlank()) return false
            val u = uri.trim()
            return (u.startsWith("mongodb://", ignoreCase = true) || u.startsWith("mongodb+srv://", ignoreCase = true)) &&
                !u.contains("<db_username>", ignoreCase = true) &&
                !u.contains("<password>", ignoreCase = true)
        }
    }

    fun loadSettings(): AppSettings {
        if (!settingsFile.exists()) {
            val defaults = AppSettings(mongoConnectionString = getEmbeddedMongoUri())
            saveSettings(defaults)
            return defaults
        }
        return try {
            val loaded = json.decodeFromString<AppSettings>(settingsFile.readText())
            var updated = loaded
            if (!isValidMongoUri(updated.mongoConnectionString)) {
                val embedded = getEmbeddedMongoUri()
                if (isValidMongoUri(embedded)) {
                    updated = updated.copy(mongoConnectionString = embedded)
                }
            }
            if (updated.geminiModel.isBlank() || updated.geminiModel == "gemini-2.5-flash" || updated.geminiModel == "gemini-3.8-flash") {
                updated = updated.copy(geminiModel = "gemini-3-flash-preview")
            }
            if (updated != loaded) saveSettings(updated)
            updated
        } catch (_: Exception) {
            AppSettings()
        }
    }

    fun saveSettings(settings: AppSettings) {
        settingsFile.writeText(json.encodeToString(settings))
    }

    private val kanjiCacheFile: File get() = File(context.filesDir, "kanji_cache.json")

    fun syncSystemGeminiConfig(settings: AppSettings): Pair<Boolean, AppSettings> {
        return try {
            val db = tryGetMongoDatabase(settings) ?: return false to settings
            val doc = db.getCollection("app_config").find(Document("_id", "global")).firstOrNull()
                ?: return false to settings
            val remoteKey = doc.getString("GeminiApiKey") ?: doc.getString("geminiApiKey") ?: ""
            val remoteModel = doc.getString("GeminiModel") ?: doc.getString("geminiModel") ?: settings.geminiModel
            val updated = settings.copy(
                geminiApiKey = remoteKey.ifBlank { settings.geminiApiKey },
                geminiModel = remoteModel.ifBlank { "gemini-3-flash-preview" }
            )
            saveSettings(updated)
            true to updated
        } catch (_: Throwable) {
            false to settings
        }
    }

    fun saveSystemGeminiConfig(settings: AppSettings, apiKey: String, model: String): Pair<Boolean, String> {
        return try {
            val db = tryGetMongoDatabase(settings)
                ?: return false to "Không thể kết nối đến server, vui lòng kiểm tra lại"
            val doc = Document("_id", "global")
                .append("GeminiApiKey", apiKey.trim())
                .append("GeminiModel", model.ifBlank { "gemini-3-flash-preview" }.trim())
                .append("UpdatedAtUtc", Date())
                .append("UpdatedBy", AppSettings.ADMIN_USERNAME)
            db.getCollection("app_config").replaceOne(
                Document("_id", "global"),
                doc,
                ReplaceOptions().upsert(true)
            )
            saveSettings(settings.copy(geminiApiKey = apiKey.trim(), geminiModel = model.ifBlank { "gemini-3-flash-preview" }.trim()))
            true to "✅ Đã lưu Gemini API lên Server Cơ sở dữ liệu!"
        } catch (e: Throwable) {
            false to "❌ Lỗi lưu cấu hình: ${e.message}"
        }
    }

    fun getKanjiAnalysis(settings: AppSettings, kanji: String): KanjiAnalysis? {
        val key = kanji.trim()
        if (key.isBlank()) return null
        val localList = loadKanjiCacheLocal()
        localList.firstOrNull { it.kanji == key }?.let { return it }

        return try {
            val db = tryGetMongoDatabase(settings) ?: return null
            val doc = db.getCollection("kanji_analysis").find(Document("_id", key)).firstOrNull() ?: return null
            @Suppress("UNCHECKED_CAST")
            val compDocs = (doc.get("Compounds") ?: doc.get("compounds")) as? List<Document> ?: emptyList()
            val analysis = KanjiAnalysis(
                id = key,
                kanji = key,
                sinoVietnamese = doc.getString("SinoVietnamese") ?: doc.getString("sinoVietnamese") ?: "",
                meaning = doc.getString("Meaning") ?: doc.getString("meaning") ?: "",
                onYomi = doc.getString("OnYomi") ?: doc.getString("onYomi") ?: "",
                kunYomi = doc.getString("KunYomi") ?: doc.getString("kunYomi") ?: "",
                radicals = doc.getString("Radicals") ?: doc.getString("radicals") ?: "",
                strokeInfo = doc.getString("StrokeInfo") ?: doc.getString("strokeInfo") ?: "",
                mnemonic = doc.getString("Mnemonic") ?: doc.getString("mnemonic") ?: "",
                compounds = compDocs.map { c ->
                    KanjiCompound(
                        word = c.getString("Word") ?: c.getString("word") ?: "",
                        reading = c.getString("Reading") ?: c.getString("reading") ?: "",
                        meaning = c.getString("Meaning") ?: c.getString("meaning") ?: ""
                    )
                }
            )
            saveKanjiCacheLocal(localList.filterNot { it.kanji == key } + analysis)
            analysis
        } catch (_: Throwable) {
            null
        }
    }

    fun saveKanjiAnalysis(settings: AppSettings, analysis: KanjiAnalysis) {
        val key = analysis.kanji.trim()
        if (key.isBlank()) return
        val normalized = analysis.copy(id = key, kanji = key, updatedAtMillis = System.currentTimeMillis())
        val localList = loadKanjiCacheLocal().filterNot { it.kanji == key } + normalized
        saveKanjiCacheLocal(localList)

        runCatching {
            val db = tryGetMongoDatabase(settings) ?: return
            val doc = Document("_id", key)
                .append("Kanji", key)
                .append("SinoVietnamese", normalized.sinoVietnamese)
                .append("Meaning", normalized.meaning)
                .append("OnYomi", normalized.onYomi)
                .append("KunYomi", normalized.kunYomi)
                .append("Radicals", normalized.radicals)
                .append("StrokeInfo", normalized.strokeInfo)
                .append("Mnemonic", normalized.mnemonic)
                .append("Compounds", normalized.compounds.map {
                    Document("Word", it.word).append("Reading", it.reading).append("Meaning", it.meaning)
                })
                .append("UpdatedAtUtc", Date(normalized.updatedAtMillis))
            db.getCollection("kanji_analysis").replaceOne(Document("_id", key), doc, ReplaceOptions().upsert(true))
        }
    }

    private fun loadKanjiCacheLocal(): List<KanjiAnalysis> {
        if (!kanjiCacheFile.exists()) return emptyList()
        return runCatching { json.decodeFromString<List<KanjiAnalysis>>(kanjiCacheFile.readText()) }.getOrDefault(emptyList())
    }

    private fun saveKanjiCacheLocal(list: List<KanjiAnalysis>) {
        runCatching { kanjiCacheFile.writeText(json.encodeToString(list)) }
    }

    private fun dbFileFor(settings: AppSettings): File =
        if (settings.currentUserId.isBlank()) File(context.filesDir, "database.json")
        else File(context.filesDir, "database_${settings.currentUserId}.json")

    private fun resolveUserId(settings: AppSettings): String =
        settings.currentUserId.ifBlank { settings.currentUsername.trim().lowercase() }

    fun loadDatabase(): MangJpDatabase {
        val settings = loadSettings()
        if (settings.currentUsername.isBlank()) {
            isCloudConnected = false
            lastSyncMessage = "💾 Cục bộ (Chế độ khách)"
            return loadLocalOrSeed(settings)
        }
        val userId = resolveUserId(settings)
        if (isValidMongoUri(settings.mongoConnectionString)) {
            try {
                val cloudDb = loadFromMongo(settings.mongoConnectionString, settings.mongoDatabaseName, userId)
                if (cloudDb.decks.isEmpty() && cloudDb.items.isEmpty() && cloudDb.lessonNotes.isEmpty()) {
                    val localOrSeeded = loadLocalOrSeed(settings)
                    saveToMongo(localOrSeeded, settings.mongoConnectionString, settings.mongoDatabaseName, userId)
                    saveLocal(localOrSeeded, settings)
                    isCloudConnected = true
                    lastSyncMessage = "☁ Đã lưu trực tuyến"
                    return localOrSeeded
                }
                saveLocal(cloudDb, settings)
                isCloudConnected = true
                lastSyncMessage = "☁ Đã lưu trực tuyến"
                return cloudDb
            } catch (e: Throwable) {
                Log.e("MangJP", "loadFromMongo failed", e)
                isCloudConnected = false
                lastSyncMessage = "💾 Offline (${e.message?.take(30) ?: e.javaClass.simpleName})"
            }
        } else {
            isCloudConnected = false
            lastSyncMessage = "💾 Cục bộ"
        }
        return loadLocalOrSeed(settings)
    }

    fun saveDatabaseLocalOnly(db: MangJpDatabase) = saveLocal(db, loadSettings())

    fun saveDatabase(db: MangJpDatabase) {
        val settings = loadSettings()
        saveLocal(db, settings)
        if (settings.currentUsername.isBlank()) {
            isCloudConnected = false
            lastSyncMessage = "💾 Cục bộ (Chế độ khách)"
            return
        }
        if (!isValidMongoUri(settings.mongoConnectionString)) return
        val userId = resolveUserId(settings)
        try {
            saveToMongo(db, settings.mongoConnectionString, settings.mongoDatabaseName, userId)
            isCloudConnected = true
            lastSyncMessage = "☁ Đã lưu trực tuyến"
        } catch (e: Throwable) {
            Log.e("MangJP", "saveToMongo failed", e)
            isCloudConnected = false
            lastSyncMessage = "💾 Lỗi sync (${e.message?.take(28) ?: e.javaClass.simpleName})"
        }
    }

    fun testMongoConnection(connectionString: String, databaseName: String): Pair<Boolean, String> {
        if (!isValidMongoUri(connectionString)) {
            return false to "Chuỗi kết nối chưa hợp lệ hoặc còn <db_username>."
        }
        return try {
            val client = getOrCreateMongoClient(connectionString)
            val db = client.getDatabase(databaseName.ifBlank { "HocNhatCungMangJP" }.trim())
            db.runCommand(Document("ping", 1))
            true to "Kết nối Server thành công!"
        } catch (e: Throwable) {
            Log.e("MangJP", "testMongoConnection failed", e)
            false to "Kết nối thất bại (${e.javaClass.simpleName}): ${e.message}"
        }
    }

    private fun loadLocalOrSeed(settings: AppSettings = loadSettings()): MangJpDatabase {
        val file = dbFileFor(settings)
        if (!file.exists()) {
            val seeded = createStarterDatabase()
            saveLocal(seeded, settings)
            return seeded
        }
        return try {
            json.decodeFromString<MangJpDatabase>(file.readText())
        } catch (_: Exception) {
            MangJpDatabase()
        }
    }

    private fun saveLocal(db: MangJpDatabase, settings: AppSettings = loadSettings()) {
        dbFileFor(settings).writeText(json.encodeToString(db))
    }

    fun tryGetMongoDatabase(settings: AppSettings): com.mongodb.client.MongoDatabase? {
        if (!isValidMongoUri(settings.mongoConnectionString)) return null
        val client = getOrCreateMongoClient(settings.mongoConnectionString)
        return client.getDatabase(settings.mongoDatabaseName.ifBlank { "HocNhatCungMangJP" }.trim())
    }

    private fun getOrCreateMongoClient(rawUri: String): MongoClient {
        val trimmed = rawUri.trim()
        synchronized(clientLock) {
            if (cachedClient != null && cachedUri == trimmed) return cachedClient!!
            val resolvedUri = if (trimmed.startsWith("mongodb+srv://", ignoreCase = true)) {
                resolveSrvViaDoh(trimmed)
            } else {
                trimmed
            }
            val settings = MongoClientSettings.builder()
                .applyConnectionString(ConnectionString(resolvedUri))
                .applyToClusterSettings { it.serverSelectionTimeout(12, TimeUnit.SECONDS) }
                .applyToSocketSettings {
                    it.connectTimeout(10, TimeUnit.SECONDS)
                    it.readTimeout(15, TimeUnit.SECONDS)
                }
                .build()
            val client = MongoClients.create(settings)
            cachedClient = client
            cachedUri = trimmed
            return client
        }
    }

    /**
     * Android lacks javax.naming (JNDI) for DNS SRV lookup.
     * Resolve _mongodb._tcp.<host> SRV + TXT via Google DoH into a standard mongodb:// seed URI.
     */
    private fun resolveSrvViaDoh(srvUri: String): String {
        val withoutScheme = srvUri.removePrefix("mongodb+srv://")
        val atIdx = withoutScheme.indexOf('@')
        val authPart = if (atIdx >= 0) withoutScheme.substring(0, atIdx) else ""
        val rest = if (atIdx >= 0) withoutScheme.substring(atIdx + 1) else withoutScheme
        val slashIdx = rest.indexOf('/')
        val host = if (slashIdx >= 0) rest.substring(0, slashIdx) else rest
        val suffix = if (slashIdx >= 0) rest.substring(slashIdx) else "/"

        val srvJson = resolveDoh("_mongodb._tcp.$host", "SRV")
        val srvAnswers = json.parseToJsonElement(srvJson).jsonObject["Answer"]?.jsonArray
            ?: throw IllegalStateException("Không phân giải được SRV cho $host")

        val seeds = srvAnswers.mapNotNull { ans ->
            val data = ans.jsonObject["data"]?.jsonPrimitive?.content ?: return@mapNotNull null
            val parts = data.trim().split(" ")
            if (parts.size >= 4) "${parts[3].trimEnd('.')}:${parts[2]}" else null
        }
        if (seeds.isEmpty()) throw IllegalStateException("Không thể kết nối đến server, vui lòng kiểm tra lại.")

        val txtOptions = try {
            val txtJson = resolveDoh(host, "TXT")
            val txtAnswers = json.parseToJsonElement(txtJson).jsonObject["Answer"]?.jsonArray
            txtAnswers?.firstOrNull()?.jsonObject?.get("data")?.jsonPrimitive?.content?.replace("\"", "")?.trim() ?: ""
        } catch (_: Exception) {
            ""
        }

        val queryJoin = if (suffix.contains("?")) "&" else "?"
        val extraParams = listOfNotNull(
            txtOptions.takeIf { it.isNotBlank() },
            "ssl=true".takeIf { !txtOptions.contains("ssl=", true) && !suffix.contains("ssl=", true) }
        ).joinToString("&")

        val authPrefix = if (authPart.isNotBlank()) "$authPart@" else ""
        return "mongodb://$authPrefix${seeds.joinToString(",")}$suffix${if (extraParams.isNotBlank()) "$queryJoin$extraParams" else ""}"
    }

    private fun resolveDoh(name: String, type: String): String {
        return try {
            fetchText("https://dns.google/resolve?name=$name&type=$type")
        } catch (_: Exception) {
            fetchText("https://cloudflare-dns.com/dns-query?name=$name&type=$type", acceptJson = true)
        }
    }

    private fun fetchText(urlStr: String, acceptJson: Boolean = false): String {
        val conn = (URL(urlStr).openConnection() as HttpURLConnection).apply {
            connectTimeout = 6_000
            readTimeout = 6_000
            if (acceptJson) setRequestProperty("Accept", "application/dns-json")
        }
        return conn.inputStream.bufferedReader().readText()
    }

    private fun loadFromMongo(uri: String, dbName: String, userId: String): MangJpDatabase {
        val client = getOrCreateMongoClient(uri)
        val db = client.getDatabase(dbName.ifBlank { "HocNhatCungMangJP" }.trim())
        val userFilter = Document("UserId", userId)

        var decks = db.getCollection("decks").find(userFilter).map { doc ->
            StudyDeck(
                id = doc.getString("_id") ?: "",
                userId = userId,
                title = doc.getString("Title") ?: doc.getString("title") ?: "",
                description = doc.getString("Description") ?: doc.getString("description") ?: "",
                category = parseEnum(doc.get("Category") ?: doc.get("category"), DeckCategory.Vocabulary),
                createdAtMillis = doc.getDate("CreatedAt")?.time ?: doc.getDate("createdAt")?.time ?: System.currentTimeMillis(),
                bestMatchSeconds = doc.getDouble("BestMatchSeconds") ?: doc.getDouble("bestMatchSeconds")
            )
        }.toList()

        var items = db.getCollection("items").find(userFilter).map { doc ->
            StudyItem(
                id = doc.getString("_id") ?: "",
                userId = userId,
                deckId = doc.getString("DeckId") ?: doc.getString("deckId") ?: "",
                type = parseEnum(doc.get("Type") ?: doc.get("type"), StudyItemType.Vocabulary),
                term = doc.getString("Term") ?: doc.getString("term") ?: "",
                reading = doc.getString("Reading") ?: doc.getString("reading") ?: "",
                meaning = doc.getString("Meaning") ?: doc.getString("meaning") ?: "",
                exampleJp = doc.getString("ExampleJp") ?: doc.getString("exampleJp") ?: "",
                exampleVi = doc.getString("ExampleVi") ?: doc.getString("exampleVi") ?: "",
                note = doc.getString("Note") ?: doc.getString("note") ?: "",
                imageUrl = doc.getString("ImageUrl") ?: doc.getString("imageUrl") ?: "",
                createdAtMillis = doc.getDate("CreatedAt")?.time ?: System.currentTimeMillis(),
                status = parseEnum(doc.get("Status") ?: doc.get("status"), MasteryStatus.New),
                repetitions = (doc.get("Repetitions") as? Number)?.toInt() ?: 0,
                easeFactor = (doc.get("EaseFactor") as? Number)?.toDouble() ?: 2.5,
                intervalDays = (doc.get("IntervalDays") as? Number)?.toInt() ?: 0,
                nextReviewAtMillis = doc.getDate("NextReviewAt")?.time,
                lastReviewedAtMillis = doc.getDate("LastReviewedAt")?.time,
                correctCount = (doc.get("CorrectCount") as? Number)?.toInt() ?: 0,
                wrongCount = (doc.get("WrongCount") as? Number)?.toInt() ?: 0
            )
        }.toList()

        var notes = db.getCollection("lesson_notes").find(userFilter).map { doc ->
            LessonNote(
                id = doc.getString("_id") ?: "",
                userId = userId,
                studyDateMillis = doc.getDate("StudyDate")?.time ?: System.currentTimeMillis(),
                studyTime = doc.getString("StudyTime") ?: "",
                title = doc.getString("Title") ?: "",
                youtubeLink1 = doc.getString("YoutubeLink1") ?: "",
                youtubeLink2 = doc.getString("YoutubeLink2") ?: "",
                youtubeLink3 = doc.getString("YoutubeLink3") ?: "",
                preparationMaterials = doc.getString("PreparationMaterials") ?: "",
                contentPlainText = doc.getString("ContentPlainText") ?: "",
                contentXaml = doc.getString("ContentXaml") ?: "",
                homework = doc.getString("Homework") ?: "",
                nextSessionPlan = doc.getString("NextSessionPlan") ?: "",
                googleEventId = doc.getString("GoogleEventId") ?: "",
                updatedAtMillis = doc.getDate("UpdatedAt")?.time ?: System.currentTimeMillis()
            )
        }.toList()

        var stats = db.getCollection("user_stats").find(Document("_id", userId)).firstOrNull()

        // One-time legacy migration for data created before per-user partitioning
        if (decks.isEmpty() && items.isEmpty() && notes.isEmpty()) {
            val anyOwned = db.getCollection("decks").countDocuments(Document("UserId", Document("\$nin", listOf(null, "")))) > 0
            if (!anyOwned) {
                val legacyFilter = Document("\$or", listOf(Document("UserId", null), Document("UserId", "")))
                decks = db.getCollection("decks").find(legacyFilter).map { doc ->
                    StudyDeck(
                        id = doc.getString("_id") ?: "",
                        userId = userId,
                        title = doc.getString("Title") ?: doc.getString("title") ?: "",
                        description = doc.getString("Description") ?: doc.getString("description") ?: "",
                        createdAtMillis = doc.getDate("CreatedAt")?.time ?: doc.getDate("createdAt")?.time ?: System.currentTimeMillis(),
                        bestMatchSeconds = doc.getDouble("BestMatchSeconds") ?: doc.getDouble("bestMatchSeconds")
                    )
                }.toList()
                items = db.getCollection("items").find(legacyFilter).map { doc ->
                    StudyItem(
                        id = doc.getString("_id") ?: "",
                        userId = userId,
                        deckId = doc.getString("DeckId") ?: doc.getString("deckId") ?: "",
                        type = parseEnum(doc.get("Type") ?: doc.get("type"), StudyItemType.Vocabulary),
                        term = doc.getString("Term") ?: doc.getString("term") ?: "",
                        reading = doc.getString("Reading") ?: doc.getString("reading") ?: "",
                        meaning = doc.getString("Meaning") ?: doc.getString("meaning") ?: "",
                        exampleJp = doc.getString("ExampleJp") ?: doc.getString("exampleJp") ?: "",
                        exampleVi = doc.getString("ExampleVi") ?: doc.getString("exampleVi") ?: "",
                        note = doc.getString("Note") ?: doc.getString("note") ?: "",
                        createdAtMillis = doc.getDate("CreatedAt")?.time ?: System.currentTimeMillis(),
                        status = parseEnum(doc.get("Status") ?: doc.get("status"), MasteryStatus.New),
                        repetitions = (doc.get("Repetitions") as? Number)?.toInt() ?: 0,
                        easeFactor = (doc.get("EaseFactor") as? Number)?.toDouble() ?: 2.5,
                        intervalDays = (doc.get("IntervalDays") as? Number)?.toInt() ?: 0,
                        nextReviewAtMillis = doc.getDate("NextReviewAt")?.time,
                        lastReviewedAtMillis = doc.getDate("LastReviewedAt")?.time,
                        correctCount = (doc.get("CorrectCount") as? Number)?.toInt() ?: 0,
                        wrongCount = (doc.get("WrongCount") as? Number)?.toInt() ?: 0
                    )
                }.toList()
                notes = db.getCollection("lesson_notes").find(legacyFilter).map { doc ->
                    LessonNote(
                        id = doc.getString("_id") ?: "",
                        userId = userId,
                        studyDateMillis = doc.getDate("StudyDate")?.time ?: System.currentTimeMillis(),
                        studyTime = doc.getString("StudyTime") ?: "",
                        title = doc.getString("Title") ?: "",
                        youtubeLink1 = doc.getString("YoutubeLink1") ?: "",
                        youtubeLink2 = doc.getString("YoutubeLink2") ?: "",
                        youtubeLink3 = doc.getString("YoutubeLink3") ?: "",
                        preparationMaterials = doc.getString("PreparationMaterials") ?: "",
                        contentPlainText = doc.getString("ContentPlainText") ?: "",
                        contentXaml = doc.getString("ContentXaml") ?: "",
                        homework = doc.getString("Homework") ?: "",
                        nextSessionPlan = doc.getString("NextSessionPlan") ?: "",
                        googleEventId = doc.getString("GoogleEventId") ?: "",
                        updatedAtMillis = doc.getDate("UpdatedAt")?.time ?: System.currentTimeMillis()
                    )
                }.toList()
                if (stats == null) {
                    stats = db.getCollection("user_stats").find(Document("_id", "default")).firstOrNull()
                }
                if (decks.isNotEmpty() || items.isNotEmpty() || notes.isNotEmpty()) {
                    val migrated = MangJpDatabase(
                        decks = decks,
                        items = items,
                        lessonNotes = notes,
                        dailyStreak = (stats?.get("DailyStreak") as? Number)?.toInt() ?: 0,
                        lastStudyDateMillis = stats?.getDate("LastStudyDate")?.time,
                        totalReviewsToday = (stats?.get("TotalReviewsToday") as? Number)?.toInt() ?: 0,
                        reviewsTodayDateMillis = stats?.getDate("ReviewsTodayDate")?.time
                    )
                    db.getCollection("decks").deleteMany(legacyFilter)
                    db.getCollection("items").deleteMany(legacyFilter)
                    db.getCollection("lesson_notes").deleteMany(legacyFilter)
                    saveToMongo(migrated, uri, dbName, userId)
                }
            }
        }

        return MangJpDatabase(
            decks = decks,
            items = items,
            lessonNotes = notes,
            dailyStreak = (stats?.get("DailyStreak") as? Number)?.toInt() ?: 0,
            lastStudyDateMillis = stats?.getDate("LastStudyDate")?.time,
            totalReviewsToday = (stats?.get("TotalReviewsToday") as? Number)?.toInt() ?: 0,
            reviewsTodayDateMillis = stats?.getDate("ReviewsTodayDate")?.time
        )
    }

    private fun saveToMongo(data: MangJpDatabase, uri: String, dbName: String, userId: String) {
        val client = getOrCreateMongoClient(uri)
        val db = client.getDatabase(dbName.ifBlank { "HocNhatCungMangJP" }.trim())
        val userFilter = Document("UserId", userId)

        val decksCol = db.getCollection("decks")
        decksCol.deleteMany(userFilter)
        if (data.decks.isNotEmpty()) {
            decksCol.insertMany(data.decks.map { d ->
                Document("_id", d.id)
                    .append("UserId", userId)
                    .append("Title", d.title)
                    .append("Description", d.description)
                    .append("CreatedAt", Date(d.createdAtMillis))
                    .append("BestMatchSeconds", d.bestMatchSeconds)
            })
        }

        val itemsCol = db.getCollection("items")
        itemsCol.deleteMany(userFilter)
        if (data.items.isNotEmpty()) {
            itemsCol.insertMany(data.items.map { i ->
                Document("_id", i.id)
                    .append("UserId", userId)
                    .append("DeckId", i.deckId)
                    .append("Type", i.type.ordinal)
                    .append("Term", i.term)
                    .append("Reading", i.reading)
                    .append("Meaning", i.meaning)
                    .append("ExampleJp", i.exampleJp)
                    .append("ExampleVi", i.exampleVi)
                    .append("Note", i.note)
                    .append("ImageUrl", i.imageUrl)
                    .append("CreatedAt", Date(i.createdAtMillis))
                    .append("Status", i.status.ordinal)
                    .append("Repetitions", i.repetitions)
                    .append("EaseFactor", i.easeFactor)
                    .append("IntervalDays", i.intervalDays)
                    .append("NextReviewAt", i.nextReviewAtMillis?.let { Date(it) })
                    .append("LastReviewedAt", i.lastReviewedAtMillis?.let { Date(it) })
                    .append("CorrectCount", i.correctCount)
                    .append("WrongCount", i.wrongCount)
            })
        }

        val notesCol = db.getCollection("lesson_notes")
        notesCol.deleteMany(userFilter)
        if (data.lessonNotes.isNotEmpty()) {
            notesCol.insertMany(data.lessonNotes.map { n ->
                Document("_id", n.id)
                    .append("UserId", userId)
                    .append("StudyDate", Date(n.studyDateMillis))
                    .append("StudyTime", n.studyTime)
                    .append("Title", n.title)
                    .append("YoutubeLink1", n.youtubeLink1)
                    .append("YoutubeLink2", n.youtubeLink2)
                    .append("YoutubeLink3", n.youtubeLink3)
                    .append("PreparationMaterials", n.preparationMaterials)
                    .append("ContentPlainText", n.contentPlainText)
                    .append("ContentXaml", n.contentXaml)
                    .append("Homework", n.homework)
                    .append("NextSessionPlan", n.nextSessionPlan)
                    .append("GoogleEventId", n.googleEventId)
                    .append("UpdatedAt", Date(n.updatedAtMillis))
            })
        }

        val statsDoc = Document("_id", userId)
            .append("DailyStreak", data.dailyStreak)
            .append("LastStudyDate", data.lastStudyDateMillis?.let { Date(it) })
            .append("TotalReviewsToday", data.totalReviewsToday)
            .append("ReviewsTodayDate", data.reviewsTodayDateMillis?.let { Date(it) })
        db.getCollection("user_stats").replaceOne(Document("_id", userId), statsDoc, ReplaceOptions().upsert(true))
    }

    private inline fun <reified T : Enum<T>> parseEnum(raw: Any?, fallback: T): T {
        val values = enumValues<T>()
        return when (raw) {
            is Number -> values.getOrElse(raw.toInt()) { fallback }
            is String -> values.firstOrNull { it.name.equals(raw, ignoreCase = true) } ?: fallback
            else -> fallback
        }
    }

    private fun createStarterDatabase(): MangJpDatabase {
        val now = System.currentTimeMillis()
        val deck = StudyDeck(
            title = "[Dữ liệu mẫu] Bộ từ vựng — Giao tiếp & Ngữ pháp cơ bản",
            description = "Dữ liệu mẫu để bạn trải nghiệm ngay Flashcard, Trắc nghiệm, Ghép thẻ & Ôn tập.",
            createdAtMillis = now
        )
        val items = listOf(
            StudyItem(deckId = deck.id, term = "覚える", reading = "おぼえる", meaning = "ghi nhớ, nhớ", exampleJp = "毎日新しい単語を十個覚えます。", exampleVi = "Mỗi ngày tôi nhớ 10 từ vựng mới.", note = "Tha động từ nhóm 2", status = MasteryStatus.Forgotten, nextReviewAtMillis = now - 300_000),
            StudyItem(deckId = deck.id, term = "復習する", reading = "ふくしゅうする", meaning = "ôn tập", exampleJp = "寝る前に今日の文法を復習します。", exampleVi = "Trước khi ngủ tôi ôn lại ngữ pháp hôm nay.", note = "Danh từ + する", status = MasteryStatus.Learning, repetitions = 1, intervalDays = 1, nextReviewAtMillis = now - 3600_000),
            StudyItem(deckId = deck.id, term = "頑張る", reading = "がんばる", meaning = "cố gắng, nỗ lực", exampleJp = "日本語の試験に向けて頑張りましょう！", exampleVi = "Hãy cùng cố gắng cho kỳ thi tiếng Nhật nào!", note = "Động từ nhóm 1"),
            StudyItem(deckId = deck.id, type = StudyItemType.Grammar, term = "〜てしまう", reading = "〜てしまう", meaning = "lỡ làm gì / hoàn thành xong", exampleJp = "大事な約束を忘れてしまった。", exampleVi = "Tôi lỡ quên mất cuộc hẹn quan trọng rồi.", note = "Thường mang sắc thái tiếc nuối hoặc hoàn tất"),
            StudyItem(deckId = deck.id, term = "習慣", reading = "しゅうかん", meaning = "thói quen", exampleJp = "早起きの習慣をつけたいです。", exampleVi = "Tôi muốn tạo thói quen dậy sớm.", note = "Kanji: TẬP QUÁN", status = MasteryStatus.Mastered, repetitions = 4, intervalDays = 14, nextReviewAtMillis = now + 10 * 86_400_000L)
        )
        val note = LessonNote(
            studyDateMillis = now,
            studyTime = "20:00 - 21:30",
            title = "[Dữ liệu mẫu] Buổi 1 — Ôn trợ từ は/が & Mẫu 〜てしまう",
            preparationMaterials = "Giáo trình Minna N4",
            contentPlainText = "Dữ liệu mẫu buổi học:\n• Phân biệt は (chủ đề) và が (chủ ngữ mới)\n• Mẫu 〜てしまう diễn tả lỡ làm gì",
            homework = "Đặt 5 câu với 〜てしまう và ôn lại bộ từ mẫu.",
            nextSessionPlan = "Học ngữ pháp 〜ておく và luyện nghe N4."
        )
        return MangJpDatabase(decks = listOf(deck), items = items, lessonNotes = listOf(note))
    }
}
