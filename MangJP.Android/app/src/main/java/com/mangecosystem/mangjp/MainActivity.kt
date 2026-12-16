package com.mangecosystem.mangjp

import android.Manifest
import android.content.pm.PackageManager
import android.os.Build
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.LibraryBooks
import androidx.compose.material.icons.automirrored.rounded.MenuBook
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.Bolt
import androidx.compose.material.icons.rounded.CalendarMonth
import androidx.compose.material.icons.rounded.CenterFocusStrong
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.LocalFireDepartment
import androidx.compose.material.icons.rounded.Menu
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material3.DrawerValue
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalDrawerSheet
import androidx.compose.material3.ModalNavigationDrawer
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.rememberDrawerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import androidx.lifecycle.viewmodel.compose.viewModel
import com.mangecosystem.mangjp.core.SpacedRepetitionEngine
import com.mangecosystem.mangjp.ui.MainTab
import com.mangecosystem.mangjp.ui.MangJpViewModel
import com.mangecosystem.mangjp.ui.components.OnboardingDialog
import com.mangecosystem.mangjp.ui.components.SplashScreen
import com.mangecosystem.mangjp.ui.screens.AuthScreen
import com.mangecosystem.mangjp.ui.screens.CalendarScreen
import com.mangecosystem.mangjp.ui.screens.ImportAiScreen
import com.mangecosystem.mangjp.ui.screens.LessonNotesScreen
import com.mangecosystem.mangjp.ui.screens.LibraryScreen
import com.mangecosystem.mangjp.ui.screens.SettingsScreen
import com.mangecosystem.mangjp.ui.screens.StudyArenaScreen
import com.mangecosystem.mangjp.ui.theme.MangColors
import com.mangecosystem.mangjp.ui.theme.MangJpTheme
import kotlinx.coroutines.launch

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            MangJpRootApp()
        }
    }
}

private data class NavMeta(
    val tab: MainTab,
    val label: String,
    val shortLabel: String,
    val icon: ImageVector
)

@Composable
fun MangJpRootApp(vm: MangJpViewModel = viewModel()) {
    val uiState by vm.state.collectAsState()
    val context = LocalContext.current

    val permissionLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.RequestPermission()
    ) { }

    LaunchedEffect(Unit) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            if (ContextCompat.checkSelfPermission(context, Manifest.permission.POST_NOTIFICATIONS)
                != PackageManager.PERMISSION_GRANTED
            ) {
                permissionLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
            }
        }
    }

    MangJpTheme(themeMode = uiState.settings.themeMode) {
        if (uiState.isLoading) {
            SplashScreen()
            return@MangJpTheme
        }

        if (uiState.showAuthScreen) {
            AuthScreen(
                isBusy = uiState.isAuthBusy,
                errorMessage = uiState.authError,
                onLogin = { u, p -> vm.login(u, p) },
                onRegister = { u, f, e, p -> vm.register(u, f, e, p) },
                onContinueAsGuest = { vm.continueAsGuest() }
            )
            return@MangJpTheme
        }

        if (uiState.showOnboarding) {
            OnboardingDialog(
                initialApiKey = uiState.settings.geminiApiKey,
                onComplete = { vm.completeOnboarding(it) }
            )
        }

        val drawerState = rememberDrawerState(DrawerValue.Closed)
        val scope = rememberCoroutineScope()

        val dueSummary = remember(uiState.db.items) {
            SpacedRepetitionEngine.getDueSummary(uiState.db.items)
        }

        val allTabs = remember {
            listOf(
                NavMeta(MainTab.Notes, "Ghi chép bài học", "Ghi chép", Icons.AutoMirrored.Rounded.MenuBook),
                NavMeta(MainTab.Library, "Thư viện & Bộ từ", "Thư viện", Icons.AutoMirrored.Rounded.LibraryBooks),
                NavMeta(MainTab.SmartReview, "Ôn tập thông minh", "Ôn SRS", Icons.Rounded.Bolt),
                NavMeta(MainTab.Import, "Nhập AI (Ảnh / Chữ)", "Nhập AI", Icons.Rounded.AutoAwesome),
                NavMeta(MainTab.Arena, "Đấu trường Học", "Học tập", Icons.Rounded.CenterFocusStrong),
                NavMeta(MainTab.Calendar, "Lịch học", "Lịch học", Icons.Rounded.CalendarMonth),
                NavMeta(MainTab.Settings, "Cài đặt & Cloud", "Cài đặt", Icons.Rounded.Settings)
            )
        }

        val bottomTabs = remember(allTabs) {
            listOf(allTabs[0], allTabs[1], allTabs[3], allTabs[4], allTabs[5])
        }

        val currentTitle = allTabs.firstOrNull { it.tab == uiState.currentTab }?.label ?: "MăngJP"

        ModalNavigationDrawer(
            drawerState = drawerState,
            drawerContent = {
                ModalDrawerSheet(
                    modifier = Modifier
                        .fillMaxWidth(0.78f)
                        .widthIn(max = 290.dp),
                    drawerShape = RoundedCornerShape(topEnd = 22.dp, bottomEnd = 22.dp),
                    drawerContainerColor = MaterialTheme.colorScheme.surface
                ) {
                    Column(
                        modifier = Modifier
                            .fillMaxSize()
                            .statusBarsPadding()
                            .navigationBarsPadding()
                            .padding(horizontal = 14.dp, vertical = 12.dp)
                    ) {
                        // Brand header + close button
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.SpaceBetween
                        ) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Image(
                                    painter = painterResource(R.drawable.mangjp_logo),
                                    contentDescription = "MăngJP Logo",
                                    modifier = Modifier.size(36.dp)
                                )
                                Spacer(Modifier.width(10.dp))
                                Column {
                                    Text("MăngJP", fontSize = 17.sp, fontWeight = FontWeight.Bold)
                                    Text(
                                        "MDJP_Ver_1.6.0",
                                        fontSize = 10.5.sp,
                                        color = MaterialTheme.colorScheme.primary,
                                        fontWeight = FontWeight.SemiBold
                                    )
                                }
                            }
                            IconButton(
                                onClick = { scope.launch { drawerState.close() } },
                                modifier = Modifier.size(34.dp)
                            ) {
                                Icon(
                                    Icons.Rounded.Close,
                                    contentDescription = "Đóng menu",
                                    tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                    modifier = Modifier.size(18.dp)
                                )
                            }
                        }

                        Spacer(Modifier.height(10.dp))

                        // Compact Sync Status Pill
                        Surface(
                            shape = RoundedCornerShape(10.dp),
                            color = MaterialTheme.colorScheme.surfaceVariant,
                            border = BorderStroke(0.75.dp, MaterialTheme.colorScheme.outline),
                            modifier = Modifier.fillMaxWidth()
                        ) {
                            Row(
                                modifier = Modifier.padding(horizontal = 10.dp, vertical = 7.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Box(
                                    modifier = Modifier
                                        .size(7.dp)
                                        .clip(CircleShape)
                                        .background(
                                            if (uiState.syncStatus.contains("Atlas", ignoreCase = true) ||
                                                uiState.syncStatus.contains("Đã đồng bộ", ignoreCase = true)
                                            ) MangColors.SuccessGreen else MaterialTheme.colorScheme.primary
                                        )
                                )
                                Spacer(Modifier.width(8.dp))
                                Text(
                                    text = uiState.syncStatus,
                                    fontSize = 11.5.sp,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                        }

                        HorizontalDivider(
                            modifier = Modifier.padding(vertical = 10.dp),
                            color = MaterialTheme.colorScheme.outline
                        )

                        // Scrollable Navigation Items
                        Column(
                            modifier = Modifier
                                .weight(1f)
                                .verticalScroll(rememberScrollState()),
                            verticalArrangement = Arrangement.spacedBy(4.dp)
                        ) {
                            Text(
                                "KHÔNG GIAN HỌC TẬP",
                                fontSize = 10.sp,
                                fontWeight = FontWeight.Bold,
                                letterSpacing = 0.6.sp,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                                modifier = Modifier.padding(horizontal = 8.dp, vertical = 4.dp)
                            )

                            allTabs.filter { it.tab != MainTab.Settings }.forEach { meta ->
                                val selected = uiState.currentTab == meta.tab
                                val badgeCount = when (meta.tab) {
                                    MainTab.Notes -> uiState.db.lessonNotes.size
                                    MainTab.Library -> uiState.db.decks.size
                                    MainTab.SmartReview -> dueSummary.totalDueCount
                                    else -> 0
                                }
                                DrawerMenuRow(
                                    label = meta.label,
                                    icon = meta.icon,
                                    selected = selected,
                                    badgeCount = badgeCount,
                                    onClick = {
                                        vm.switchTab(meta.tab)
                                        scope.launch { drawerState.close() }
                                    }
                                )
                            }

                            HorizontalDivider(
                                modifier = Modifier.padding(vertical = 8.dp),
                                color = MaterialTheme.colorScheme.outline
                            )

                            Text(
                                "HỆ THỐNG",
                                fontSize = 10.sp,
                                fontWeight = FontWeight.Bold,
                                letterSpacing = 0.6.sp,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                                modifier = Modifier.padding(horizontal = 8.dp, vertical = 4.dp)
                            )

                            val settingsMeta = allTabs.last()
                            DrawerMenuRow(
                                label = settingsMeta.label,
                                icon = settingsMeta.icon,
                                selected = uiState.currentTab == MainTab.Settings,
                                badgeCount = 0,
                                onClick = {
                                    vm.switchTab(MainTab.Settings)
                                    scope.launch { drawerState.close() }
                                }
                            )
                        }

                        Spacer(Modifier.height(8.dp))

                        // Pinned Streak Footer
                        Surface(
                            shape = RoundedCornerShape(12.dp),
                            color = MaterialTheme.colorScheme.surfaceVariant,
                            border = BorderStroke(0.75.dp, MaterialTheme.colorScheme.outline),
                            modifier = Modifier.fillMaxWidth()
                        ) {
                            Row(
                                modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp),
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.SpaceBetween
                            ) {
                                Row(verticalAlignment = Alignment.CenterVertically) {
                                    Box(
                                        modifier = Modifier
                                            .size(30.dp)
                                            .clip(RoundedCornerShape(8.dp))
                                            .background(MaterialTheme.colorScheme.primaryContainer),
                                        contentAlignment = Alignment.Center
                                    ) {
                                        Icon(
                                            Icons.Rounded.LocalFireDepartment,
                                            contentDescription = null,
                                            tint = MaterialTheme.colorScheme.primary,
                                            modifier = Modifier.size(18.dp)
                                        )
                                    }
                                    Spacer(Modifier.width(10.dp))
                                    Column {
                                        Text("Chuỗi học tập", fontWeight = FontWeight.Bold, fontSize = 12.5.sp)
                                        Text(
                                            "Hôm nay: ${uiState.db.totalReviewsToday} lượt",
                                            fontSize = 11.sp,
                                            color = MaterialTheme.colorScheme.onSurfaceVariant
                                        )
                                    }
                                }
                                Text(
                                    "${uiState.db.dailyStreak} ngày",
                                    fontWeight = FontWeight.Bold,
                                    fontSize = 13.5.sp,
                                    color = MaterialTheme.colorScheme.primary
                                )
                            }
                        }
                    }
                }
            }
        ) {
            Scaffold(
                modifier = Modifier
                    .fillMaxSize()
                    .imePadding(),
                containerColor = MaterialTheme.colorScheme.background,
                topBar = {
                    Surface(color = MaterialTheme.colorScheme.surface) {
                        Column(modifier = Modifier.statusBarsPadding()) {
                            Row(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .height(56.dp)
                                    .padding(horizontal = 8.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                IconButton(onClick = { scope.launch { drawerState.open() } }) {
                                    Icon(Icons.Rounded.Menu, contentDescription = "Menu")
                                }
                                Spacer(Modifier.width(4.dp))
                                Column(modifier = Modifier.weight(1f)) {
                                    Text(
                                        text = currentTitle,
                                        fontSize = 16.sp,
                                        fontWeight = FontWeight.Bold,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                    Text(
                                        text = uiState.syncStatus,
                                        fontSize = 10.5.sp,
                                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                }
                                if (dueSummary.totalDueCount > 0) {
                                    Surface(
                                        modifier = Modifier
                                            .clip(RoundedCornerShape(999.dp))
                                            .clickable { vm.switchTab(MainTab.SmartReview) },
                                        shape = RoundedCornerShape(999.dp),
                                        color = MaterialTheme.colorScheme.primaryContainer,
                                        border = BorderStroke(0.75.dp, MaterialTheme.colorScheme.primary.copy(alpha = 0.4f))
                                    ) {
                                        Row(
                                            modifier = Modifier.padding(horizontal = 10.dp, vertical = 5.dp),
                                            verticalAlignment = Alignment.CenterVertically
                                        ) {
                                            Icon(
                                                Icons.Rounded.Bolt,
                                                contentDescription = null,
                                                tint = MaterialTheme.colorScheme.primary,
                                                modifier = Modifier.size(14.dp)
                                            )
                                            Spacer(Modifier.width(3.dp))
                                            Text(
                                                "${dueSummary.totalDueCount}",
                                                fontSize = 12.sp,
                                                fontWeight = FontWeight.Bold,
                                                color = MaterialTheme.colorScheme.primary
                                            )
                                        }
                                    }
                                }
                            }
                            HorizontalDivider(thickness = 0.75.dp, color = MaterialTheme.colorScheme.outline)
                        }
                    }
                },
                bottomBar = {
                    Surface(color = MaterialTheme.colorScheme.surface) {
                        Column(modifier = Modifier.navigationBarsPadding()) {
                            HorizontalDivider(thickness = 0.75.dp, color = MaterialTheme.colorScheme.outline)
                            Row(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .height(60.dp)
                                    .padding(horizontal = 6.dp),
                                horizontalArrangement = Arrangement.SpaceAround,
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                bottomTabs.forEach { meta ->
                                    val selected = uiState.currentTab == meta.tab ||
                                        (meta.tab == MainTab.Arena && uiState.currentTab == MainTab.SmartReview)
                                    val fg = if (selected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant
                                    Column(
                                        modifier = Modifier
                                            .weight(1f)
                                            .clip(RoundedCornerShape(12.dp))
                                            .clickable { vm.switchTab(meta.tab) }
                                            .padding(vertical = 6.dp),
                                        horizontalAlignment = Alignment.CenterHorizontally,
                                        verticalArrangement = Arrangement.Center
                                    ) {
                                        Box(
                                            modifier = Modifier
                                                .clip(RoundedCornerShape(999.dp))
                                                .background(
                                                    if (selected) MaterialTheme.colorScheme.primaryContainer
                                                    else MaterialTheme.colorScheme.surface
                                                )
                                                .padding(horizontal = 12.dp, vertical = 3.dp),
                                            contentAlignment = Alignment.Center
                                        ) {
                                            Icon(
                                                meta.icon,
                                                contentDescription = meta.shortLabel,
                                                tint = fg,
                                                modifier = Modifier.size(20.dp)
                                            )
                                        }
                                        Spacer(Modifier.height(2.dp))
                                        Text(
                                            text = meta.shortLabel,
                                            fontSize = 10.5.sp,
                                            fontWeight = if (selected) FontWeight.Bold else FontWeight.Medium,
                                            color = fg,
                                            maxLines = 1,
                                            overflow = TextOverflow.Ellipsis
                                        )
                                    }
                                }
                            }
                        }
                    }
                }
            ) { innerPadding ->
                Box(
                    modifier = Modifier
                        .fillMaxSize()
                        .padding(innerPadding)
                ) {
                    when (uiState.currentTab) {
                        MainTab.Notes -> LessonNotesScreen(
                            notes = uiState.db.lessonNotes,
                            selectedNoteId = uiState.selectedNoteId,
                            onSelectNote = { vm.selectNote(it) },
                            onSaveNote = { vm.saveLessonNote(it) },
                            onDeleteNote = { vm.deleteLessonNote(it) },
                            onSendToAi = { vm.sendNoteTextToAi(it) }
                        )

                        MainTab.Library -> LibraryScreen(
                            db = uiState.db,
                            selectedDeckId = uiState.selectedDeckId,
                            onSelectDeck = { vm.selectDeck(it) },
                            onStartStudy = { deck, mode -> vm.startDeckStudy(deck, mode) },
                            onSmartReview = { vm.switchTab(MainTab.SmartReview) },
                            onDeleteDeck = { vm.deleteDeck(it) },
                            onDeleteItem = { vm.deleteItem(it) },
                            onSpeak = { vm.speakJapanese(it) },
                            onGoToImport = { vm.switchTab(MainTab.Import) }
                        )

                        MainTab.Import -> ImportAiScreen(
                            settings = uiState.settings,
                            prefillText = uiState.prefillImportText,
                            onSaveDeck = { title, items -> vm.saveImportedDeck(title, items) },
                            onShowToast = { msg, ok -> vm.showToast(msg, ok) }
                        )

                        MainTab.Arena, MainTab.SmartReview -> StudyArenaScreen(
                            title = uiState.arenaTitle,
                            deck = uiState.arenaDeck,
                            items = uiState.arenaItems,
                            mode = uiState.arenaMode,
                            onSwitchMode = { vm.switchArenaMode(it) },
                            onItemReviewed = { item, rating -> vm.recordItemReview(item, rating) },
                            onMatchBestTime = { deck, sec -> vm.updateDeckBestMatch(deck, sec) },
                            onSpeak = { vm.speakJapanese(it) },
                            onBackToLibrary = { vm.switchTab(MainTab.Library) }
                        )

                        MainTab.Calendar -> CalendarScreen(
                            uiState = uiState,
                            onOpenNote = { note ->
                                vm.selectNote(note.id)
                                vm.switchTab(MainTab.Notes)
                            },
                            onSaveNote = { vm.saveLessonNote(it) },
                            onDeleteNote = { vm.deleteLessonNote(it) },
                            onPushToGoogle = { vm.pushNoteToGoogleCalendar(it) }
                        )

                        MainTab.Settings -> SettingsScreen(
                            uiState = uiState,
                            onSaveSettings = { vm.saveSettings(it) },
                            onUpdateTheme = { vm.updateThemeMode(it) },
                            onTestMongo = { uri, dbName -> vm.testMongoConnection(uri, dbName) },
                            onReloadMongo = { vm.reloadFromMongo() },
                            onConnectGoogleCalendar = { id, secret -> vm.connectGoogleCalendar(id, secret) },
                            onDisconnectGoogleCalendar = { vm.disconnectGoogleCalendar() },
                            onTestStudyReminder = { mins, tpl -> vm.testStudyReminder(mins, tpl) },
                            onTestSrsReminder = { vm.testSrsReminder() },
                            onReplayOnboarding = { vm.replayOnboarding() },
                            onOpenAuth = { vm.openAuthScreen() },
                            onLogout = { vm.logout() },
                            onShowToast = { msg, ok -> vm.showToast(msg, ok) }
                        )
                    }

                    AnimatedVisibility(
                        visible = uiState.toastMessage != null,
                        enter = fadeIn(),
                        exit = fadeOut(),
                        modifier = Modifier
                            .align(Alignment.BottomCenter)
                            .padding(16.dp)
                    ) {
                        val isSuccess = uiState.toastIsSuccess
                        Surface(
                            shape = RoundedCornerShape(12.dp),
                            color = if (isSuccess) MangColors.SuccessBgLight else MaterialTheme.colorScheme.primaryContainer,
                            border = BorderStroke(
                                1.dp,
                                if (isSuccess) MangColors.SuccessGreen else MaterialTheme.colorScheme.primary
                            ),
                            shadowElevation = 4.dp
                        ) {
                            Text(
                                text = uiState.toastMessage.orEmpty(),
                                color = if (isSuccess) MangColors.SuccessFgLight else MaterialTheme.colorScheme.primary,
                                fontWeight = FontWeight.SemiBold,
                                fontSize = 13.sp,
                                modifier = Modifier.padding(horizontal = 16.dp, vertical = 10.dp)
                            )
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun DrawerMenuRow(
    label: String,
    icon: ImageVector,
    selected: Boolean,
    badgeCount: Int,
    onClick: () -> Unit
) {
    val bg = if (selected) MaterialTheme.colorScheme.primaryContainer else MaterialTheme.colorScheme.surface
    val fg = if (selected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurface
    val iconColor = if (selected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant

    Row(
        modifier = Modifier
            .fillMaxWidth()
            .height(44.dp)
            .clip(RoundedCornerShape(11.dp))
            .background(bg)
            .clickable(onClick = onClick)
            .padding(horizontal = 10.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Icon(
            icon,
            contentDescription = null,
            tint = iconColor,
            modifier = Modifier.size(19.dp)
        )
        Spacer(Modifier.width(12.dp))
        Text(
            text = label,
            fontSize = 13.5.sp,
            fontWeight = if (selected) FontWeight.Bold else FontWeight.Medium,
            color = fg,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
            modifier = Modifier.weight(1f)
        )
        if (badgeCount > 0) {
            Surface(
                shape = RoundedCornerShape(999.dp),
                color = if (selected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.surfaceVariant
            ) {
                Text(
                    text = badgeCount.toString(),
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold,
                    color = if (selected) MaterialTheme.colorScheme.onPrimary else MaterialTheme.colorScheme.onSurfaceVariant,
                    modifier = Modifier.padding(horizontal = 7.dp, vertical = 2.dp)
                )
            }
        }
    }
}
