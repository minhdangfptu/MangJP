package com.mangecosystem.mangjp.ui.screens

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.CalendarMonth
import androidx.compose.material.icons.rounded.CloudQueue
import androidx.compose.material.icons.rounded.Coffee
import androidx.compose.material.icons.rounded.ContentCopy
import androidx.compose.material.icons.rounded.Link
import androidx.compose.material.icons.rounded.LinkOff
import androidx.compose.material.icons.rounded.NotificationsActive
import androidx.compose.material.icons.rounded.Palette
import androidx.compose.material.icons.rounded.Person
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.Save
import androidx.compose.material.icons.rounded.Schedule
import androidx.compose.material.icons.rounded.School
import androidx.compose.material.icons.rounded.Sync
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.mangecosystem.mangjp.core.AppSettings
import com.mangecosystem.mangjp.core.AppThemeMode
import com.mangecosystem.mangjp.core.GoogleCalendarService
import com.mangecosystem.mangjp.ui.MangJpUiState
import com.mangecosystem.mangjp.ui.components.MangCard
import com.mangecosystem.mangjp.ui.components.MangPillChip
import com.mangecosystem.mangjp.ui.components.MangPrimaryButton
import com.mangecosystem.mangjp.ui.components.MangSecondaryButton
import com.mangecosystem.mangjp.ui.components.MangSectionHeader
import com.mangecosystem.mangjp.ui.components.MangTextField

private enum class SettingsSubTab(val label: String) {
    Ai("Gemini AI"),
    Cloud("Cloud & Google"),
    Notifications("Thông báo"),
    System("Hệ thống")
}

@Composable
fun SettingsScreen(
    uiState: MangJpUiState,
    onSaveSettings: (AppSettings) -> Unit,
    onUpdateTheme: (AppThemeMode) -> Unit,
    onTestMongo: (String, String) -> Unit,
    onReloadMongo: () -> Unit,
    onConnectGoogleCalendar: (String, String) -> Unit,
    onDisconnectGoogleCalendar: () -> Unit,
    onTestStudyReminder: (Int, String) -> Unit,
    onTestSrsReminder: () -> Unit,
    onReplayOnboarding: () -> Unit,
    onOpenAuth: () -> Unit,
    onLogout: () -> Unit,
    onShowToast: (String, Boolean) -> Unit,
    modifier: Modifier = Modifier
) {
    val isAdmin = uiState.settings.currentUsername.equals(AppSettings.ADMIN_USERNAME, ignoreCase = true)
    val visibleTabs = remember(isAdmin) {
        if (isAdmin) SettingsSubTab.entries else SettingsSubTab.entries.filter { it != SettingsSubTab.Ai }
    }
    var activeSubTab by remember(isAdmin) {
        mutableStateOf(if (isAdmin) SettingsSubTab.Ai else SettingsSubTab.Cloud)
    }
    var geminiKey by remember(uiState.settings.geminiApiKey) { mutableStateOf(uiState.settings.geminiApiKey) }
    var geminiModel by remember(uiState.settings.geminiModel) { mutableStateOf(uiState.settings.geminiModel) }
    var mongoUri by remember(uiState.settings.mongoConnectionString) { mutableStateOf(uiState.settings.mongoConnectionString) }
    var mongoDb by remember(uiState.settings.mongoDatabaseName) { mutableStateOf(uiState.settings.mongoDatabaseName) }

    var googleClientId by remember(uiState.settings.googleClientId) { mutableStateOf(uiState.settings.googleClientId) }
    var googleClientSecret by remember(uiState.settings.googleClientSecret) { mutableStateOf(uiState.settings.googleClientSecret) }
    var googleCalendarId by remember(uiState.settings.googleCalendarId) { mutableStateOf(uiState.settings.googleCalendarId) }
    var googleReminderMinutes by remember(uiState.settings.googleReminderMinutes) { mutableStateOf(uiState.settings.googleReminderMinutes.toString()) }
    var googleAutoSync by remember(uiState.settings.googleCalendarAutoSync) { mutableStateOf(uiState.settings.googleCalendarAutoSync) }

    var srsEnabled by remember(uiState.settings.notificationsEnabled) { mutableStateOf(uiState.settings.notificationsEnabled) }
    var srsInterval by remember(uiState.settings.reminderIntervalMinutes) { mutableStateOf(uiState.settings.reminderIntervalMinutes.toString()) }
    var studyReminderEnabled by remember(uiState.settings.studyTimeReminderEnabled) { mutableStateOf(uiState.settings.studyTimeReminderEnabled) }
    var studyLeadMinutes by remember(uiState.settings.studyTimeReminderLeadMinutes) { mutableStateOf(uiState.settings.studyTimeReminderLeadMinutes.toString()) }
    var studyTemplate by remember(uiState.settings.studyTimeReminderTemplate) { mutableStateOf(uiState.settings.studyTimeReminderTemplate) }

    val clipboardManager = LocalClipboardManager.current

    fun buildCurrentSettings(): AppSettings = uiState.settings.copy(
        geminiApiKey = geminiKey.trim(),
        geminiModel = geminiModel.trim().ifBlank { "gemini-2.5-flash" },
        mongoConnectionString = mongoUri.trim(),
        mongoDatabaseName = mongoDb.trim().ifBlank { "HocNhatCungMangJP" },
        googleClientId = googleClientId.trim(),
        googleClientSecret = googleClientSecret.trim(),
        googleCalendarId = googleCalendarId.trim().ifBlank { "primary" },
        googleReminderMinutes = googleReminderMinutes.toIntOrNull()?.coerceIn(0, 40320) ?: 120,
        googleCalendarAutoSync = googleAutoSync,
        notificationsEnabled = srsEnabled,
        reminderIntervalMinutes = srsInterval.toIntOrNull()?.coerceIn(5, 1440) ?: 30,
        studyTimeReminderEnabled = studyReminderEnabled,
        studyTimeReminderLeadMinutes = studyLeadMinutes.toIntOrNull()?.coerceIn(1, 720) ?: 30,
        studyTimeReminderTemplate = studyTemplate.ifBlank {
            "Sắp đến giờ học \"{title}\" lúc {time} (còn {minutes} phút)! Chuẩn bị: {prep}"
        }
    )

    LazyColumn(
        modifier = modifier.fillMaxSize(),
        contentPadding = PaddingValues(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        item {
            LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                items(visibleTabs) { tab ->
                    MangPillChip(
                        label = tab.label,
                        selected = activeSubTab == tab,
                        onClick = { activeSubTab = tab }
                    )
                }
            }
        }

        when (activeSubTab) {
            SettingsSubTab.Ai -> {
                item {
                    MangCard {
                        MangSectionHeader(
                            title = "Gemini Free API",
                            subtitle = "Phân tích ảnh chụp và văn bản từ vựng mỗi ngày",
                            icon = Icons.Rounded.AutoAwesome
                        )
                        MangTextField(
                            value = geminiKey,
                            onValueChange = { geminiKey = it },
                            label = "Gemini API Key (Google AI Studio)",
                            placeholder = "Dán Gemini API Key (AIza...)..."
                        )
                        Text(
                            "CHỌN MODEL AI",
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                        LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            val models = listOf("gemini-3.5-flash-lite", "gemini-3.5-flash", "gemini-2.5-pro")
                            items(models) { model ->
                                MangPillChip(
                                    label = model,
                                    selected = geminiModel == model,
                                    onClick = { geminiModel = model }
                                )
                            }
                        }
                        MangPrimaryButton(
                            text = "Lưu cấu hình AI",
                            icon = Icons.Rounded.Save,
                            onClick = { onSaveSettings(buildCurrentSettings()) },
                            modifier = Modifier.fillMaxWidth()
                        )
                    }
                }
            }

            SettingsSubTab.Cloud -> {
                item {
                    MangCard {
                        MangSectionHeader(
                            title = "Server Cơ sở dữ liệu",
                            subtitle = uiState.syncStatus,
                            icon = Icons.Rounded.CloudQueue
                        )
                        Text(
                            "Đồng bộ bộ từ, ghi chép, lịch học và tiến độ học tập giữa Windows & Android.",
                            fontSize = 12.5.sp,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                        if (isAdmin) {
                            MangTextField(
                                value = mongoUri,
                                onValueChange = { mongoUri = it },
                                label = "Connection String",
                                placeholder = "mongodb+srv://<username>:<password>@<cluster>.mongodb.net/"
                            )
                            MangTextField(
                                value = mongoDb,
                                onValueChange = { mongoDb = it },
                                label = "Tên Database",
                                placeholder = "HocNhatCungMangJP"
                            )
                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                horizontalArrangement = Arrangement.spacedBy(8.dp)
                            ) {
                                MangSecondaryButton(
                                    text = "Kiểm tra kết nối",
                                    icon = Icons.Rounded.Sync,
                                    onClick = { onTestMongo(mongoUri.trim(), mongoDb.trim()) },
                                    modifier = Modifier.weight(1f)
                                )
                                MangPrimaryButton(
                                    text = "Lưu & Đồng bộ",
                                    icon = Icons.Rounded.Save,
                                    onClick = { onSaveSettings(buildCurrentSettings()) },
                                    modifier = Modifier.weight(1f)
                                )
                            }
                        } else {
                            MangSecondaryButton(
                                text = "Kiểm tra kết nối",
                                icon = Icons.Rounded.Sync,
                                onClick = { onTestMongo(mongoUri.trim(), mongoDb.trim()) },
                                modifier = Modifier.fillMaxWidth()
                            )
                        }
                        MangSecondaryButton(
                            text = "Tải lại dữ liệu từ Server",
                            icon = Icons.Rounded.Refresh,
                            onClick = onReloadMongo,
                            modifier = Modifier.fillMaxWidth()
                        )
                    }
                }

                item {
                    val gConnected = GoogleCalendarService.isConnected(uiState.settings)
                    MangCard {
                        MangSectionHeader(
                            title = "Kết nối Google Calendar",
                            subtitle = if (gConnected) "Đã kết nối" else "Chưa kết nối",
                            icon = Icons.Rounded.CalendarMonth
                        )
                        Text(
                            "Tự động đẩy buổi học mới lên Google Calendar và nhắc trước 2 tiếng (120 phút).",
                            fontSize = 12.5.sp,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                        MangTextField(
                            value = googleClientId,
                            onValueChange = { googleClientId = it },
                            label = "Google OAuth Client ID (Desktop App)",
                            placeholder = "xxx.apps.googleusercontent.com"
                        )
                        MangTextField(
                            value = googleClientSecret,
                            onValueChange = { googleClientSecret = it },
                            label = "Google OAuth Client Secret (nếu có)",
                            placeholder = "GOCSPX-..."
                        )
                        MangTextField(
                            value = googleCalendarId,
                            onValueChange = { googleCalendarId = it },
                            label = "Calendar ID (mặc định: primary)",
                            placeholder = "primary"
                        )
                        MangTextField(
                            value = googleReminderMinutes,
                            onValueChange = { googleReminderMinutes = it.filter { ch -> ch.isDigit() } },
                            label = "Nhắc trước giờ học (phút · mặc định 120 = 2 tiếng)",
                            placeholder = "120"
                        )
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text("Tự động đồng bộ khi lưu buổi học mới", fontSize = 13.5.sp, modifier = Modifier.weight(1f))
                            Switch(checked = googleAutoSync, onCheckedChange = { googleAutoSync = it })
                        }
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            MangPrimaryButton(
                                text = if (gConnected) "Kết nối lại" else "Kết nối Google",
                                icon = Icons.Rounded.Link,
                                onClick = {
                                    onSaveSettings(buildCurrentSettings())
                                    onConnectGoogleCalendar(googleClientId, googleClientSecret)
                                },
                                modifier = Modifier.weight(1f)
                            )
                            MangSecondaryButton(
                                text = "Ngắt kết nối",
                                icon = Icons.Rounded.LinkOff,
                                onClick = onDisconnectGoogleCalendar,
                                modifier = Modifier.weight(1f)
                            )
                        }
                    }
                }
            }

            SettingsSubTab.Notifications -> {
                item {
                    MangCard {
                        MangSectionHeader(
                            title = "Nhắc ôn Spaced Repetition",
                            subtitle = "Tự động nhắc từ chưa nhớ & đến hạn ôn",
                            icon = Icons.Rounded.NotificationsActive
                        )
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text("Bật thông báo nhắc ôn định kỳ", fontSize = 14.sp)
                            Switch(checked = srsEnabled, onCheckedChange = { srsEnabled = it })
                        }
                        MangTextField(
                            value = srsInterval,
                            onValueChange = { srsInterval = it.filter { ch -> ch.isDigit() } },
                            label = "Chu kỳ kiểm tra (phút)",
                            placeholder = "30"
                        )
                        MangSecondaryButton(
                            text = "Gửi thông báo ôn tập thử",
                            icon = Icons.Rounded.NotificationsActive,
                            onClick = onTestSrsReminder,
                            modifier = Modifier.fillMaxWidth()
                        )
                    }
                }

                item {
                    MangCard {
                        MangSectionHeader(
                            title = "Nhắc giờ học tiếng Nhật",
                            subtitle = "Thông báo trước giờ học theo lịch đã đặt",
                            icon = Icons.Rounded.Schedule
                        )
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text("Bật nhắc trước giờ học", fontSize = 14.sp)
                            Switch(checked = studyReminderEnabled, onCheckedChange = { studyReminderEnabled = it })
                        }
                        MangTextField(
                            value = studyLeadMinutes,
                            onValueChange = { studyLeadMinutes = it.filter { ch -> ch.isDigit() } },
                            label = "Nhắc trước giờ học (phút)",
                            placeholder = "30"
                        )
                        MangTextField(
                            value = studyTemplate,
                            onValueChange = { studyTemplate = it },
                            label = "Mẫu nội dung ({title}, {time}, {minutes}, {prep})",
                            singleLine = false,
                            minLines = 2,
                            maxLines = 4
                        )
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            MangSecondaryButton(
                                text = "Test giờ học",
                                onClick = {
                                    onTestStudyReminder(
                                        studyLeadMinutes.toIntOrNull() ?: 30,
                                        studyTemplate
                                    )
                                },
                                modifier = Modifier.weight(1f)
                            )
                            MangPrimaryButton(
                                text = "Lưu thông báo",
                                icon = Icons.Rounded.Save,
                                onClick = { onSaveSettings(buildCurrentSettings()) },
                                modifier = Modifier.weight(1f)
                            )
                        }
                    }
                }
            }

            SettingsSubTab.System -> {
                item {
                    val isLoggedIn = uiState.settings.currentUsername.isNotBlank()
                    MangCard {
                        MangSectionHeader(
                            title = if (isLoggedIn) uiState.settings.currentFullName.ifBlank { uiState.settings.currentUsername } else "Chế độ khách",
                            subtitle = if (isLoggedIn) "@${uiState.settings.currentUsername} · ${uiState.settings.currentEmail}" else "Chưa đăng nhập tài khoản MăngJP",
                            icon = Icons.Rounded.Person
                        )
                        if (isLoggedIn) {
                            MangSecondaryButton(
                                text = "Đăng xuất tài khoản",
                                onClick = onLogout,
                                modifier = Modifier.fillMaxWidth()
                            )
                        } else {
                            MangPrimaryButton(
                                text = "Đăng nhập / Đăng ký",
                                onClick = onOpenAuth,
                                modifier = Modifier.fillMaxWidth()
                            )
                        }
                    }
                }

                item {
                    MangCard {
                        MangSectionHeader(
                            title = "Giao diện & Hệ thống",
                            subtitle = "MDJP_Ver_1.12.12 · Phát triển bởi Minh Đặng",
                            icon = Icons.Rounded.Palette
                        )
                        Text(
                            "CHẾ ĐỘ HIỂN THỊ",
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            listOf(
                                AppThemeMode.System to "Hệ thống",
                                AppThemeMode.Light to "Sáng",
                                AppThemeMode.Dark to "Tối"
                            ).forEach { (mode, label) ->
                                MangPillChip(
                                    label = label,
                                    selected = uiState.settings.themeMode == mode,
                                    onClick = { onUpdateTheme(mode) },
                                    modifier = Modifier.weight(1f)
                                )
                            }
                        }

                        MangSecondaryButton(
                            text = "Xem lại hướng dẫn (Onboarding)",
                            icon = Icons.Rounded.School,
                            onClick = onReplayOnboarding,
                            modifier = Modifier.fillMaxWidth()
                        )
                    }
                }

                item {
                    MangCard(borderColor = MaterialTheme.colorScheme.primary) {
                        MangSectionHeader(
                            title = "Buy Me a Coffee",
                            subtitle = "Ủng hộ Măng Ecosystem",
                            icon = Icons.Rounded.Coffee
                        )
                        Text(
                            "Nếu MăngJP giúp bạn học tiếng Nhật hiệu quả hơn, bạn có thể mời Minh Đặng một ly cà phê qua Momo / Ngân hàng:",
                            fontSize = 12.5.sp,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text(
                                "STK / Momo: 0398826650",
                                fontWeight = FontWeight.Bold,
                                color = MaterialTheme.colorScheme.primary,
                                fontSize = 14.sp
                            )
                            MangSecondaryButton(
                                text = "Sao chép",
                                icon = Icons.Rounded.ContentCopy,
                                onClick = {
                                    clipboardManager.setText(AnnotatedString("0398826650"))
                                    onShowToast("Đã sao chép STK 0398826650!", true)
                                }
                            )
                        }
                    }
                }
            }
        }
    }
}
