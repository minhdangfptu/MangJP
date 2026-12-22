package com.mangecosystem.mangjp.core

import android.content.Context
import com.mongodb.client.model.Filters
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import org.bson.Document
import java.io.File
import java.security.MessageDigest
import java.security.SecureRandom
import java.util.Date

data class AuthResult(
    val success: Boolean,
    val message: String,
    val user: UserAccount? = null
)

class AuthService(private val context: Context, private val store: DatabaseStore) {
    private val json = Json {
        prettyPrint = true
        ignoreUnknownKeys = true
    }

    private val usersFile: File get() = File(context.filesDir, "users.json")

    fun register(username: String, fullName: String, email: String, password: String): AuthResult {
        val cleanUser = username.trim().lowercase()
        val cleanName = fullName.trim()
        val cleanEmail = email.trim().lowercase()

        if (cleanUser == AppSettings.ADMIN_USERNAME) {
            return AuthResult(false, "Tên đăng nhập 'admin' được dành riêng cho hệ thống.")
        }
        if (cleanUser.length < 3 || cleanUser.contains(' ')) {
            return AuthResult(false, "Tên đăng nhập phải từ 3 ký tự trở lên và không có khoảng trắng.")
        }
        if (cleanName.isBlank()) {
            return AuthResult(false, "Vui lòng nhập tên đầy đủ.")
        }
        if (!cleanEmail.contains('@') || !cleanEmail.contains('.')) {
            return AuthResult(false, "Email không hợp lệ.")
        }
        if (password.length < 6) {
            return AuthResult(false, "Mật khẩu phải từ 6 ký tự trở lên.")
        }

        val settings = store.loadSettings()
        val localUsers = loadLocalUsers().toMutableList()

        val mongoCol = runCatching {
            store.tryGetMongoDatabase(settings)?.getCollection("users")
        }.getOrNull()

        if (mongoCol != null) {
            val existingDoc = runCatching {
                mongoCol.find(
                    Filters.or(
                        Filters.eq("Username", cleanUser),
                        Filters.eq("Email", cleanEmail),
                        Filters.eq("username", cleanUser),
                        Filters.eq("email", cleanEmail)
                    )
                ).firstOrNull()
            }.getOrNull()
            if (existingDoc != null) {
                return AuthResult(false, "Tên đăng nhập hoặc email đã được sử dụng.")
            }
        }

        if (localUsers.any { it.username == cleanUser || it.email == cleanEmail }) {
            return AuthResult(false, "Tên đăng nhập hoặc email đã tồn tại.")
        }

        val account = UserAccount(
            username = cleanUser,
            fullName = cleanName,
            email = cleanEmail,
            passwordHash = hashPassword(password)
        )

        if (mongoCol != null) {
            runCatching {
                mongoCol.insertOne(
                    Document("_id", account.id)
                        .append("Username", account.username)
                        .append("FullName", account.fullName)
                        .append("Email", account.email)
                        .append("PasswordHash", account.passwordHash)
                        .append("CreatedAt", Date(account.createdAtMillis))
                )
            }
        }

        localUsers.add(account)
        saveLocalUsers(localUsers)
        applySession(settings, account)
        return AuthResult(true, "Chào mừng ${account.fullName}!", account)
    }

    fun login(usernameOrEmail: String, password: String): AuthResult {
        val key = usernameOrEmail.trim().lowercase()
        if (key.isBlank() || password.isEmpty()) {
            return AuthResult(false, "Vui lòng nhập tên đăng nhập/email và mật khẩu.")
        }

        val settings = store.loadSettings()
        if (key == AppSettings.ADMIN_USERNAME) {
            if (password != AppSettings.ADMIN_PASSWORD) {
                return AuthResult(false, "Mật khẩu quản trị không chính xác.")
            }
            val adminUser = UserAccount(
                id = "builtin_admin",
                username = AppSettings.ADMIN_USERNAME,
                fullName = "Quản trị viên",
                email = "admin@mangjp.local"
            )
            applySession(settings, adminUser)
            return AuthResult(true, "Đăng nhập Quản trị viên thành công!", adminUser)
        }

        var found: UserAccount? = runCatching {
            val col = store.tryGetMongoDatabase(settings)?.getCollection("users") ?: return@runCatching null
            val doc = col.find(
                Filters.or(
                    Filters.eq("Username", key),
                    Filters.eq("Email", key),
                    Filters.eq("username", key),
                    Filters.eq("email", key)
                )
            ).firstOrNull() ?: return@runCatching null
            UserAccount(
                id = doc.getString("_id") ?: "",
                username = doc.getString("Username") ?: doc.getString("username") ?: "",
                fullName = doc.getString("FullName") ?: doc.getString("fullName") ?: "",
                email = doc.getString("Email") ?: doc.getString("email") ?: "",
                passwordHash = doc.getString("PasswordHash") ?: doc.getString("passwordHash") ?: ""
            )
        }.getOrNull()

        if (found == null) {
            found = loadLocalUsers().firstOrNull { it.username == key || it.email == key }
        }
        if (found == null) {
            return AuthResult(false, "Tài khoản không tồn tại.")
        }
        if (!verifyPassword(password, found.passwordHash)) {
            return AuthResult(false, "Mật khẩu không chính xác.")
        }

        applySession(settings, found)
        return AuthResult(true, "Đăng nhập thành công! Xin chào ${found.fullName}.", found)
    }

    fun logout(): AppSettings {
        val updated = store.loadSettings().copy(
            currentUserId = "",
            currentUsername = "",
            currentFullName = "",
            currentEmail = "",
            authSkippedAsGuest = false
        )
        store.saveSettings(updated)
        return updated
    }

    fun continueAsGuest(): AppSettings {
        val updated = store.loadSettings().copy(authSkippedAsGuest = true)
        store.saveSettings(updated)
        return updated
    }

    private fun applySession(settings: AppSettings, user: UserAccount) {
        store.saveSettings(
            settings.copy(
                currentUserId = user.id,
                currentUsername = user.username,
                currentFullName = user.fullName,
                currentEmail = user.email,
                authSkippedAsGuest = false
            )
        )
    }

    private fun loadLocalUsers(): List<UserAccount> {
        if (!usersFile.exists()) return emptyList()
        return runCatching { json.decodeFromString<List<UserAccount>>(usersFile.readText()) }.getOrDefault(emptyList())
    }

    private fun saveLocalUsers(users: List<UserAccount>) {
        usersFile.writeText(json.encodeToString(users))
    }

    companion object {
        fun hashPassword(password: String): String {
            val salt = ByteArray(16).also { SecureRandom().nextBytes(it) }
            val digest = MessageDigest.getInstance("SHA-256").digest(salt + password.toByteArray(Charsets.UTF_8))
            return "${salt.toHex()}:${digest.toHex()}"
        }

        fun verifyPassword(password: String, stored: String): Boolean {
            val parts = stored.split(':')
            if (parts.size != 2) return false
            val salt = parts[0].hexToBytes() ?: return false
            val expected = parts[1].hexToBytes() ?: return false
            val actual = MessageDigest.getInstance("SHA-256").digest(salt + password.toByteArray(Charsets.UTF_8))
            return MessageDigest.isEqual(expected, actual)
        }

        private fun ByteArray.toHex(): String = joinToString("") { "%02x".format(it) }
        private fun String.hexToBytes(): ByteArray? {
            if (length % 2 != 0) return null
            return runCatching {
                chunked(2).map { it.toInt(16).toByte() }.toByteArray()
            }.getOrNull()
        }
    }
}
