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
import androidx.compose.material.icons.automirrored.rounded.ArrowForwardIos
import androidx.compose.material.icons.automirrored.rounded.HelpOutline
import androidx.compose.material.icons.automirrored.rounded.Logout
import androidx.compose.material.icons.automirrored.rounded.LibraryBooks
import androidx.compose.material.icons.automirrored.rounded.MenuBook
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.Bolt
import androidx.compose.material.icons.rounded.CalendarMonth
import androidx.compose.material.icons.rounded.Dashboard
import androidx.compose.material.icons.rounded.Draw
import androidx.compose.material.icons.rounded.GridView
import androidx.compose.material.icons.rounded.Home
import androidx.compose.material.icons.rounded.LocalFireDepartment
import androidx.compose.material.icons.rounded.Palette
import androidx.compose.material.icons.rounded.Psychology
import androidx.compose.material.icons.rounded.Sync
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material.icons.rounded.Timer
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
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
import com.mangecosystem.mangjp.ui.screens.DashboardScreen
import com.mangecosystem.mangjp.ui.screens.DictionaryScreen
import com.mangecosystem.mangjp.ui.screens.ExerciseSolverScreen
import com.mangecosystem.mangjp.ui.screens.ImportAiScreen
import com.mangecosystem.mangjp.ui.screens.KanjiAnalysisSheet
import com.mangecosystem.mangjp.ui.screens.LessonNotesScreen
import com.mangecosystem.mangjp.ui.screens.LibraryScreen
import com.mangecosystem.mangjp.ui.screens.PomodoroSheet
import com.mangecosystem.mangjp.ui.screens.SettingsScreen
import com.mangecosystem.mangjp.ui.screens.StudyArenaScreen
import com.mangecosystem.mangjp.ui.screens.UserGuideScreen
import com.mangecosystem.mangjp.ui.screens.WritingPracticeScreen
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

        var showMoreSheet by remember { mutableStateOf(false) }

        val dueSummary = remember(uiState.db.items) {
            SpacedRepetitionEngine.getDueSummary(uiState.db.items)
        }

        val allTabs = remember {
            listOf(
                NavMeta(MainTab.Dashboard, "Hôm nay", "Hôm nay", Icons.Rounded.Dashboard),
                NavMeta(MainTab.Library, "Thư viện", "Thư viện", Icons.AutoMirrored.Rounded.LibraryBooks),
                NavMeta(MainTab.SmartReview, "Ôn tập", "Ôn", Icons.Rounded.Bolt),
                NavMeta(MainTab.Writing, "Luyện viết", "Viết", Icons.Rounded.Draw),
                NavMeta(MainTab.Solver, "Giải bài AI", "Giải bài", Icons.Rounded.Psychology),
                NavMeta(MainTab.Import, "Nhập AI", "Nhập AI", Icons.Rounded.AutoAwesome),
                NavMeta(MainTab.Dictionary, "Từ điển", "Từ điển", Icons.Rounded.Search),
                NavMeta(MainTab.Notes, "Ghi chép", "Ghi chép", Icons.AutoMirrored.Rounded.MenuBook),
                NavMeta(MainTab.Calendar, "Lịch học", "Lịch học", Icons.Rounded.CalendarMonth),
                NavMeta(MainTab.Guide, "Hướng dẫn", "Hướng dẫn", Icons.AutoMirrored.Rounded.HelpOutline),
                NavMeta(MainTab.Settings, "Cài đặt", "Cài đặt", Icons.Rounded.Settings)
            )
        }

        val secondaryTabs = remember {
            listOf(MainTab.Writing, MainTab.Solver, MainTab.Import, MainTab.Notes, MainTab.Calendar, MainTab.Guide, MainTab.Settings)
        }

        val pomoMins = uiState.pomodoroRemainingSeconds / 60
        val pomoSecs = uiState.pomodoroRemainingSeconds % 60
        val pomoTimeText = "%02d:%02d".format(pomoMins, pomoSecs)

        val greeting = remember {
            val h = java.util.Calendar.getInstance().get(java.util.Calendar.HOUR_OF_DAY)
            when (h) {
                in 5..11 -> "Chào buổi sáng"
                in 12..17 -> "Chào buổi chiều"
                else -> "Chào buổi tối"
            }
        }
        val currentTitle = when {
            showMoreSheet -> "Thêm"
            uiState.currentTab == MainTab.Dashboard -> "MăngJP"
            uiState.currentTab == MainTab.Arena -> "Phòng ôn tập"
            else -> allTabs.firstOrNull { it.tab == uiState.currentTab }?.label ?: "MăngJP"
        }
        val currentSubtitle = when {
            showMoreSheet -> null
            uiState.currentTab == MainTab.Dashboard -> if (dueSummary.totalDueCount > 0) "$greeting · ${dueSummary.totalDueCount} từ cần ôn" else "$greeting · Đã xong mục tiêu!"
            uiState.currentTab == MainTab.Library -> "${uiState.db.decks.size} bộ thẻ · ${uiState.db.items.size} thẻ"
            uiState.currentTab == MainTab.Dictionary -> "Tra nhanh Nhật – Việt & lưu thẻ"
            else -> null
        }

        Scaffold(
            modifier = Modifier
                .fillMaxSize()
                .imePadding(),
            containerColor = MaterialTheme.colorScheme.background,
            topBar = {
                Surface(
                    color = MaterialTheme.colorScheme.surface,
                    shadowElevation = 1.dp,
                    shape = RoundedCornerShape(bottomStart = 20.dp, bottomEnd = 20.dp)
                ) {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .statusBarsPadding()
                            .height(62.dp)
                            .padding(horizontal = 16.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        if (uiState.currentTab == MainTab.Dashboard) {
                            Image(
                                painter = painterResource(R.drawable.mangjp_logo),
                                contentDescription = "MăngJP",
                                modifier = Modifier
                                    .size(34.dp)
                                    .clip(RoundedCornerShape(10.dp))
                            )
                            Spacer(Modifier.width(11.dp))
                        }
                        Column(modifier = Modifier.weight(1f)) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Text(
                                    text = currentTitle,
                                    fontSize = 19.sp,
                                    fontWeight = FontWeight.ExtraBold,
                                    color = MaterialTheme.colorScheme.onSurface,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                                Spacer(Modifier.width(7.dp))
                                Box(
                                    modifier = Modifier
                                        .size(7.dp)
                                        .clip(CircleShape)
                                        .background(
                                            if (uiState.syncStatus.contains("Atlas", ignoreCase = true) ||
                                                uiState.syncStatus.contains("Đã đồng bộ", ignoreCase = true)
                                            ) MangColors.SuccessGreen else MaterialTheme.colorScheme.onSurfaceVariant.copy(alpha = 0.45f)
                                        )
                                )
                            }
                            if (!currentSubtitle.isNullOrBlank()) {
                                Text(
                                    text = currentSubtitle,
                                    fontSize = 11.5.sp,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                        }
                        Spacer(Modifier.width(8.dp))
                        // Compact Pomodoro Pill
                        Surface(
                            onClick = { vm.togglePomodoroSheet(true) },
                            shape = RoundedCornerShape(999.dp),
                            color = if (uiState.pomodoroRunning) MaterialTheme.colorScheme.primaryContainer
                            else MaterialTheme.colorScheme.surfaceVariant
                        ) {
                            Row(
                                modifier = Modifier.padding(horizontal = 11.dp, vertical = 7.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Icon(
                                    Icons.Rounded.Timer,
                                    contentDescription = "Pomodoro",
                                    tint = if (uiState.pomodoroRunning) MaterialTheme.colorScheme.primary
                                    else MaterialTheme.colorScheme.onSurfaceVariant,
                                    modifier = Modifier.size(15.dp)
                                )
                                Spacer(Modifier.width(5.dp))
                                Text(
                                    text = pomoTimeText,
                                    fontSize = 12.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = if (uiState.pomodoroRunning) MaterialTheme.colorScheme.primary
                                    else MaterialTheme.colorScheme.onSurface
                                )
                            }
                        }
                    }
                }
            },
            bottomBar = {
                Surface(
                    color = MaterialTheme.colorScheme.surface,
                    shadowElevation = 6.dp,
                    shape = RoundedCornerShape(topStart = 24.dp, topEnd = 24.dp)
                ) {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .navigationBarsPadding()
                            .height(68.dp)
                            .padding(horizontal = 6.dp),
                        horizontalArrangement = Arrangement.SpaceAround,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        BottomDockItem(
                            label = "Hôm nay",
                            icon = Icons.Rounded.Home,
                            selected = !showMoreSheet && uiState.currentTab == MainTab.Dashboard,
                            onClick = { showMoreSheet = false; vm.switchTab(MainTab.Dashboard) },
                            modifier = Modifier.weight(1f)
                        )
                        BottomDockItem(
                            label = "Thư viện",
                            icon = Icons.AutoMirrored.Rounded.LibraryBooks,
                            selected = !showMoreSheet && uiState.currentTab == MainTab.Library,
                            onClick = { showMoreSheet = false; vm.switchTab(MainTab.Library) },
                            modifier = Modifier.weight(1f)
                        )
                        // Clean flat center tab (AMIS rhythm: all 5 icons share exact same size & baseline!)
                        BottomDockItem(
                            label = "Ôn tập",
                            icon = Icons.Rounded.Bolt,
                            selected = !showMoreSheet && (uiState.currentTab == MainTab.SmartReview || uiState.currentTab == MainTab.Arena),
                            onClick = { showMoreSheet = false; vm.switchTab(MainTab.SmartReview) },
                            modifier = Modifier.weight(1f)
                        )
                        BottomDockItem(
                            label = "Từ điển",
                            icon = Icons.Rounded.Search,
                            selected = !showMoreSheet && uiState.currentTab == MainTab.Dictionary,
                            onClick = { showMoreSheet = false; vm.switchTab(MainTab.Dictionary) },
                            modifier = Modifier.weight(1f)
                        )
                        BottomDockItem(
                            label = "Thêm",
                            icon = Icons.Rounded.GridView,
                            selected = showMoreSheet || uiState.currentTab in secondaryTabs,
                            onClick = { showMoreSheet = true },
                            modifier = Modifier.weight(1f)
                        )
                    }
                }
            }
        ) { innerPadding ->
                Box(
                    modifier = Modifier
                        .fillMaxSize()
                        .padding(innerPadding)
                ) {
                if (showMoreSheet) {
                    AmisMoreHubScreen(
                        userName = uiState.settings.currentFullName.ifBlank { uiState.settings.currentUsername.ifBlank { "Khách" } },
                        syncStatus = uiState.syncStatus,
                        streakDays = uiState.db.dailyStreak,
                        deckCount = uiState.db.decks.size,
                        noteCount = uiState.db.lessonNotes.size,
                        onSelectTab = { tab ->
                            showMoreSheet = false
                            vm.switchTab(tab)
                        },
                        onOpenPomodoro = {
                            showMoreSheet = false
                            vm.togglePomodoroSheet(true)
                        },
                        onReloadData = {
                            showMoreSheet = false
                            vm.reloadFromMongo()
                        },
                        onLogout = {
                            showMoreSheet = false
                            vm.logout()
                        }
                    )
                } else when (uiState.currentTab) {
                        MainTab.Dashboard -> DashboardScreen(
                            db = uiState.db,
                            settings = uiState.settings,
                            syncStatus = uiState.syncStatus,
                            pomodoroTimeText = pomoTimeText,
                            pomodoroRunning = uiState.pomodoroRunning,
                            onStartSmartReview = { vm.switchTab(MainTab.SmartReview) },
                            onStartWeakStudy = { vm.startWeakItemsStudy() },
                            onOpenSolver = { vm.switchTab(MainTab.Solver) },
                            onOpenWriting = { vm.switchTab(MainTab.Writing) },
                            onOpenPomodoro = { vm.togglePomodoroSheet(true) },
                            onSpeak = { term, reading -> vm.speakJapanese(term, reading) },
                            onAnalyzeKanji = { vm.openKanjiAnalysis(it) }
                        )

                        MainTab.Writing -> WritingPracticeScreen(
                            decks = uiState.db.decks,
                            allItems = uiState.db.items,
                            onSpeak = { term, reading -> vm.speakJapanese(term, reading) },
                            onAnalyzeKanji = { vm.openKanjiAnalysis(it) }
                        )

                        MainTab.Solver -> ExerciseSolverScreen(
                            settings = uiState.settings,
                            onShowToast = { msg, ok -> vm.showToast(msg, ok) }
                        )

                        MainTab.Dictionary -> DictionaryScreen(
                            settings = uiState.settings,
                            existingItems = uiState.db.items,
                            onSaveWord = { item, deckId, newTitle -> vm.saveDictionaryWord(item, deckId, newTitle) },
                            onSpeak = { term, reading -> vm.speakJapanese(term, reading) },
                            onAnalyzeKanji = { vm.openKanjiAnalysis(it) },
                            onShowToast = { msg, ok -> vm.showToast(msg, ok) }
                        )

                        MainTab.Guide -> UserGuideScreen()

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
                            sessions = uiState.arenaSessions,
                            onSaveSession = { key, session -> vm.updateArenaSession(key, session) },
                            onSwitchMode = { vm.switchArenaMode(it) },
                            onItemReviewed = { item, rating -> vm.recordItemReview(item, rating) },
                            onMatchBestTime = { deck, sec -> vm.updateDeckBestMatch(deck, sec) },
                            onSpeak = { vm.speakJapanese(it) },
                            onAnalyzeKanji = { vm.openKanjiAnalysis(it) },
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

        KanjiAnalysisSheet(
            kanjiList = uiState.kanjiDialogList,
            activeKanji = uiState.activeKanji,
            analysis = uiState.kanjiAnalysis,
            isLoading = uiState.kanjiLoading,
            error = uiState.kanjiError,
            fromCache = uiState.kanjiFromCache,
            onSelectKanji = { vm.selectKanjiTab(it) },
            onRefresh = { vm.refreshActiveKanji() },
            onSpeak = { term, reading -> vm.speakJapanese(term, reading) },
            onDismiss = { vm.closeKanjiAnalysis() }
        )

        if (uiState.showPomodoroSheet) {
            val todayCal = java.util.Calendar.getInstance()
            val reviewsToday = uiState.db.reviewsTodayDateMillis?.let { ms ->
                val c = java.util.Calendar.getInstance().apply { timeInMillis = ms }
                if (c.get(java.util.Calendar.YEAR) == todayCal.get(java.util.Calendar.YEAR) &&
                    c.get(java.util.Calendar.DAY_OF_YEAR) == todayCal.get(java.util.Calendar.DAY_OF_YEAR)
                ) uiState.db.totalReviewsToday else 0
            } ?: 0
            PomodoroSheet(
                settings = uiState.settings,
                mode = uiState.pomodoroMode,
                remainingSeconds = uiState.pomodoroRemainingSeconds,
                running = uiState.pomodoroRunning,
                reviewsToday = reviewsToday,
                onStartPause = { vm.togglePomodoroStartPause() },
                onReset = { vm.resetPomodoro() },
                onSelectPreset = { m, mins -> vm.selectPomodoroPreset(m, mins) },
                onSaveGoals = { p, r -> vm.savePomodoroGoals(p, r) },
                onDismiss = { vm.togglePomodoroSheet(false) }
            )
        }
    }
}

@Composable
private fun BottomDockItem(
    label: String,
    icon: ImageVector,
    selected: Boolean,
    onClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    val fg = if (selected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant
    Column(
        modifier = modifier
            .clip(RoundedCornerShape(14.dp))
            .clickable(onClick = onClick)
            .padding(vertical = 6.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.Center
    ) {
        Icon(
            icon,
            contentDescription = label,
            tint = fg,
            modifier = Modifier.size(22.dp)
        )
        Spacer(Modifier.height(3.dp))
        Text(
            text = label,
            fontSize = 10.5.sp,
            fontWeight = if (selected) FontWeight.Bold else FontWeight.Medium,
            color = fg,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis
        )
    }
}

@Composable
private fun AmisMoreHubScreen(
    userName: String,
    syncStatus: String,
    streakDays: Int,
    deckCount: Int,
    noteCount: Int,
    onSelectTab: (MainTab) -> Unit,
    onOpenPomodoro: () -> Unit,
    onReloadData: () -> Unit,
    onLogout: () -> Unit
) {
    val initial = userName.trim().firstOrNull()?.uppercase() ?: "M"
    val friendlySync = when {
        syncStatus.contains("Atlas", ignoreCase = true) || syncStatus.contains("Đã đồng bộ", ignoreCase = true) -> "Đã đồng bộ Cloud"
        syncStatus.contains("lỗi", ignoreCase = true) -> "Mất kết nối Cloud"
        else -> syncStatus
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 16.dp, vertical = 14.dp),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        // 1. MISA AMIS-style Profile Header Card (solid clean surface, circular avatar, chevron)
        Surface(
            onClick = { onSelectTab(MainTab.Settings) },
            shape = RoundedCornerShape(20.dp),
            color = MaterialTheme.colorScheme.surface,
            modifier = Modifier.fillMaxWidth()
        ) {
            Row(
                modifier = Modifier.padding(horizontal = 16.dp, vertical = 14.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Box(
                    modifier = Modifier
                        .size(46.dp)
                        .clip(CircleShape)
                        .background(MaterialTheme.colorScheme.primaryContainer),
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        text = initial,
                        fontSize = 19.sp,
                        fontWeight = FontWeight.ExtraBold,
                        color = MaterialTheme.colorScheme.primary
                    )
                }
                Spacer(Modifier.width(14.dp))
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = userName,
                        fontSize = 16.5.sp,
                        fontWeight = FontWeight.Bold,
                        color = MaterialTheme.colorScheme.onSurface,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                    Text(
                        text = "$friendlySync · $streakDays ngày streak",
                        fontSize = 12.sp,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }
                Icon(
                    Icons.AutoMirrored.Rounded.ArrowForwardIos,
                    contentDescription = null,
                    tint = MaterialTheme.colorScheme.onSurfaceVariant,
                    modifier = Modifier.size(16.dp)
                )
            }
        }

        // 2. Section "Tính năng" (soft solid pastel icons in 4-col grid — exact AMIS style, zero gradient!)
        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
            Text(
                text = "Tính năng",
                fontSize = 16.sp,
                fontWeight = FontWeight.Bold,
                color = MaterialTheme.colorScheme.onBackground,
                modifier = Modifier.padding(horizontal = 4.dp)
            )
            Surface(
                shape = RoundedCornerShape(22.dp),
                color = MaterialTheme.colorScheme.surface,
                modifier = Modifier.fillMaxWidth()
            ) {
                Column(
                    modifier = Modifier.padding(horizontal = 8.dp, vertical = 14.dp),
                    verticalArrangement = Arrangement.spacedBy(14.dp)
                ) {
                    Row(modifier = Modifier.fillMaxWidth()) {
                        AmisPastelGridItem("Ôn tập", Icons.Rounded.Bolt, MaterialTheme.colorScheme.primary, { onSelectTab(MainTab.SmartReview) }, Modifier.weight(1f))
                        AmisPastelGridItem("Luyện viết", Icons.Rounded.Draw, MangColors.BlueInfoLight, { onSelectTab(MainTab.Writing) }, Modifier.weight(1f))
                        AmisPastelGridItem("Giải bài AI", Icons.Rounded.Psychology, androidx.compose.ui.graphics.Color(0xFF9333EA), { onSelectTab(MainTab.Solver) }, Modifier.weight(1f))
                        AmisPastelGridItem("Nhập AI", Icons.Rounded.AutoAwesome, MangColors.WarningAmberLight, { onSelectTab(MainTab.Import) }, Modifier.weight(1f))
                    }
                    Row(modifier = Modifier.fillMaxWidth()) {
                        AmisPastelGridItem("Pomodoro", Icons.Rounded.Timer, MangColors.SuccessGreen, onOpenPomodoro, Modifier.weight(1f))
                        AmisPastelGridItem("Ghi chép", Icons.AutoMirrored.Rounded.MenuBook, MangColors.BlueInfoLight, { onSelectTab(MainTab.Notes) }, Modifier.weight(1f))
                        AmisPastelGridItem("Lịch học", Icons.Rounded.CalendarMonth, MangColors.SuccessGreen, { onSelectTab(MainTab.Calendar) }, Modifier.weight(1f))
                        AmisPastelGridItem("Từ điển", Icons.Rounded.Search, MaterialTheme.colorScheme.primary, { onSelectTab(MainTab.Dictionary) }, Modifier.weight(1f))
                    }
                }
            }
        }

        // 3. Section "Ứng dụng" / Hệ thống (bold solid-color squircles with crisp white icons — exact AMIS style!)
        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
            Text(
                text = "Hệ thống",
                fontSize = 16.sp,
                fontWeight = FontWeight.Bold,
                color = MaterialTheme.colorScheme.onBackground,
                modifier = Modifier.padding(horizontal = 4.dp)
            )
            Surface(
                shape = RoundedCornerShape(22.dp),
                color = MaterialTheme.colorScheme.surface,
                modifier = Modifier.fillMaxWidth()
            ) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 8.dp, vertical = 16.dp)
                ) {
                    AmisSolidGridItem("Thư viện", Icons.AutoMirrored.Rounded.LibraryBooks, androidx.compose.ui.graphics.Color(0xFFF97316), { onSelectTab(MainTab.Library) }, Modifier.weight(1f))
                    AmisSolidGridItem("Ghi chép", Icons.AutoMirrored.Rounded.MenuBook, androidx.compose.ui.graphics.Color(0xFF10B981), { onSelectTab(MainTab.Notes) }, Modifier.weight(1f))
                    AmisSolidGridItem("Hướng dẫn", Icons.AutoMirrored.Rounded.HelpOutline, androidx.compose.ui.graphics.Color(0xFF3B82F6), { onSelectTab(MainTab.Guide) }, Modifier.weight(1f))
                    AmisSolidGridItem("Cài đặt", Icons.Rounded.Settings, androidx.compose.ui.graphics.Color(0xFF6366F1), { onSelectTab(MainTab.Settings) }, Modifier.weight(1f))
                }
            }
        }

        // 4. Section "Khác" (clean single-surface list rows with chevrons — exact AMIS pattern!)
        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
            Text(
                text = "Khác",
                fontSize = 16.sp,
                fontWeight = FontWeight.Bold,
                color = MaterialTheme.colorScheme.onBackground,
                modifier = Modifier.padding(horizontal = 4.dp)
            )
            Surface(
                shape = RoundedCornerShape(22.dp),
                color = MaterialTheme.colorScheme.surface,
                modifier = Modifier.fillMaxWidth()
            ) {
                Column(modifier = Modifier.padding(vertical = 4.dp)) {
                    AmisMoreListRow(
                        label = "Đồng bộ dữ liệu ngay",
                        icon = Icons.Rounded.Sync,
                        tint = MangColors.SuccessGreen,
                        onClick = onReloadData
                    )
                    HorizontalDivider(
                        modifier = Modifier.padding(start = 58.dp, end = 16.dp),
                        thickness = 0.75.dp,
                        color = MaterialTheme.colorScheme.outline.copy(alpha = 0.3f)
                    )
                    AmisMoreListRow(
                        label = "Giao diện & Cài đặt",
                        icon = Icons.Rounded.Palette,
                        tint = MangColors.BlueInfoLight,
                        onClick = { onSelectTab(MainTab.Settings) }
                    )
                    HorizontalDivider(
                        modifier = Modifier.padding(start = 58.dp, end = 16.dp),
                        thickness = 0.75.dp,
                        color = MaterialTheme.colorScheme.outline.copy(alpha = 0.3f)
                    )
                    AmisMoreListRow(
                        label = "Hướng dẫn sử dụng",
                        icon = Icons.AutoMirrored.Rounded.HelpOutline,
                        tint = MaterialTheme.colorScheme.onSurfaceVariant,
                        onClick = { onSelectTab(MainTab.Guide) }
                    )
                    HorizontalDivider(
                        modifier = Modifier.padding(start = 58.dp, end = 16.dp),
                        thickness = 0.75.dp,
                        color = MaterialTheme.colorScheme.outline.copy(alpha = 0.3f)
                    )
                    AmisMoreListRow(
                        label = "Đăng xuất",
                        icon = Icons.AutoMirrored.Rounded.Logout,
                        tint = MaterialTheme.colorScheme.primary,
                        isDestructive = true,
                        onClick = onLogout
                    )
                }
            }
        }

        Text(
            text = "$deckCount bộ thẻ · $noteCount ghi chép · MDJP_Ver_1.12.13",
            fontSize = 11.5.sp,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            modifier = Modifier
                .align(Alignment.CenterHorizontally)
                .padding(top = 4.dp, bottom = 8.dp)
        )
    }
}

@Composable
private fun AmisMoreListRow(
    label: String,
    icon: ImageVector,
    tint: androidx.compose.ui.graphics.Color,
    isDestructive: Boolean = false,
    onClick: () -> Unit
) {
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .clickable(onClick = onClick)
            .padding(horizontal = 16.dp, vertical = 14.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Icon(icon, contentDescription = null, tint = tint, modifier = Modifier.size(22.dp))
        Spacer(Modifier.width(14.dp))
        Text(
            text = label,
            fontSize = 14.5.sp,
            fontWeight = FontWeight.Medium,
            color = if (isDestructive) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurface,
            modifier = Modifier.weight(1f)
        )
        Icon(
            Icons.AutoMirrored.Rounded.ArrowForwardIos,
            contentDescription = null,
            tint = MaterialTheme.colorScheme.onSurfaceVariant.copy(alpha = 0.6f),
            modifier = Modifier.size(14.dp)
        )
    }
}

@Composable
private fun AmisPastelGridItem(
    label: String,
    icon: ImageVector,
    tint: androidx.compose.ui.graphics.Color,
    onClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    Column(
        modifier = modifier
            .clip(RoundedCornerShape(14.dp))
            .clickable(onClick = onClick)
            .padding(vertical = 4.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(7.dp)
    ) {
        Box(
            modifier = Modifier
                .size(50.dp)
                .clip(RoundedCornerShape(15.dp))
                .background(tint.copy(alpha = 0.14f)),
            contentAlignment = Alignment.Center
        ) {
            Icon(icon, contentDescription = label, tint = tint, modifier = Modifier.size(24.dp))
        }
        Text(
            text = label,
            fontSize = 11.5.sp,
            fontWeight = FontWeight.Medium,
            color = MaterialTheme.colorScheme.onSurface,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis
        )
    }
}

@Composable
private fun AmisSolidGridItem(
    label: String,
    icon: ImageVector,
    bgColor: androidx.compose.ui.graphics.Color,
    onClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    Column(
        modifier = modifier
            .clip(RoundedCornerShape(14.dp))
            .clickable(onClick = onClick)
            .padding(vertical = 4.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(7.dp)
    ) {
        Box(
            modifier = Modifier
                .size(50.dp)
                .clip(RoundedCornerShape(15.dp))
                .background(bgColor),
            contentAlignment = Alignment.Center
        ) {
            Icon(icon, contentDescription = label, tint = androidx.compose.ui.graphics.Color.White, modifier = Modifier.size(24.dp))
        }
        Text(
            text = label,
            fontSize = 11.5.sp,
            fontWeight = FontWeight.Medium,
            color = MaterialTheme.colorScheme.onSurface,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis
        )
    }
}
