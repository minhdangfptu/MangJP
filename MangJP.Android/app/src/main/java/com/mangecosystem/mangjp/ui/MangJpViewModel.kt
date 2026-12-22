package com.mangecosystem.mangjp.ui

import android.app.Application
import android.speech.tts.TextToSpeech
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.mangecosystem.mangjp.core.AppSettings
import com.mangecosystem.mangjp.core.AppThemeMode
import com.mangecosystem.mangjp.core.AuthService
import com.mangecosystem.mangjp.core.DatabaseStore
import com.mangecosystem.mangjp.core.DeckCategory
import com.mangecosystem.mangjp.core.GeminiParserService
import com.mangecosystem.mangjp.core.GoogleCalendarService
import com.mangecosystem.mangjp.core.KanjiAnalysis
import com.mangecosystem.mangjp.core.LessonNote
import com.mangecosystem.mangjp.core.MangJpDatabase
import com.mangecosystem.mangjp.core.MasteryStatus
import com.mangecosystem.mangjp.core.NotificationHelper
import com.mangecosystem.mangjp.core.ReviewRating
import com.mangecosystem.mangjp.core.SpacedRepetitionEngine
import com.mangecosystem.mangjp.core.StudyDeck
import com.mangecosystem.mangjp.core.StudyItem
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

enum class MainTab { Dashboard, Notes, Library, SmartReview, Writing, Import, Solver, Dictionary, Arena, Calendar, Guide, Settings }
enum class StudyMode { Flashcard, MultipleChoice, Listening, Written, Combined, Match }

data class ArenaSessionState(
    val currentIndex: Int = 0,
    val correctCount: Int = 0,
    val totalAttempts: Int = 0,
    val resultsByIndex: Map<Int, Boolean> = emptyMap(),
    val isFinished: Boolean = false
)

data class MangJpUiState(
    val isLoading: Boolean = true,
    val db: MangJpDatabase = MangJpDatabase(),
    val settings: AppSettings = AppSettings(),
    val currentTab: MainTab = MainTab.Dashboard,
    val syncStatus: String = "💾 Cục bộ",
    val selectedDeckId: String? = null,
    val selectedNoteId: String? = null,
    val arenaTitle: String = "Đấu trường Học",
    val arenaDeck: StudyDeck? = null,
    val arenaItems: List<StudyItem> = emptyList(),
    val arenaMode: StudyMode = StudyMode.Flashcard,
    val arenaSessions: Map<String, ArenaSessionState> = emptyMap(),
    val showOnboarding: Boolean = false,
    val showAuthScreen: Boolean = false,
    val isAuthBusy: Boolean = false,
    val authError: String? = null,
    val toastMessage: String? = null,
    val toastIsSuccess: Boolean = true,
    val prefillImportText: String = "",
    // Kanji Analysis Dialog
    val kanjiDialogList: List<String> = emptyList(),
    val activeKanji: String = "",
    val kanjiAnalysis: KanjiAnalysis? = null,
    val kanjiLoading: Boolean = false,
    val kanjiError: String? = null,
    val kanjiFromCache: Boolean = false,
    // Pomodoro Timer
    val showPomodoroSheet: Boolean = false,
    val pomodoroMode: String = "focus",
    val pomodoroRemainingSeconds: Int = 25 * 60,
    val pomodoroRunning: Boolean = false
) {
    val isAdmin: Boolean get() = settings.currentUsername.equals(AppSettings.ADMIN_USERNAME, ignoreCase = true)
}

class MangJpViewModel(application: Application) : AndroidViewModel(application) {
    private val store = DatabaseStore(application)
    private val authService = AuthService(application, store)
    private val _state = MutableStateFlow(MangJpUiState())
    val state: StateFlow<MangJpUiState> = _state.asStateFlow()

    private var cloudSyncJob: Job? = null
    private var toastJob: Job? = null
    private var pomodoroJob: Job? = null
    private var tts: TextToSpeech? = null
    private var ttsReady = false

    init {
        tts = TextToSpeech(application) { status ->
            if (status == TextToSpeech.SUCCESS) {
                tts?.language = Locale.JAPANESE
                tts?.setSpeechRate(0.88f)
                ttsReady = true
            }
        }
        loadInitialData()
    }

    private fun loadInitialData() {
        viewModelScope.launch {
            val startAt = System.currentTimeMillis()
            val rawSettings = withContext(Dispatchers.IO) { store.loadSettings() }
            val (syncedAi, settingsAfterAi) = withContext(Dispatchers.IO) { store.syncSystemGeminiConfig(rawSettings) }
            val today = SimpleDateFormat("yyyy-MM-dd", Locale.getDefault()).format(Date())
            val settings = if (settingsAfterAi.pomodoroDate != today) {
                settingsAfterAi.copy(pomodoroDate = today, pomodoroSessionsToday = 0).also {
                    withContext(Dispatchers.IO) { store.saveSettings(it) }
                }
            } else settingsAfterAi
            val db = withContext(Dispatchers.IO) { store.loadDatabase() }
            val elapsed = System.currentTimeMillis() - startAt
            if (elapsed < 600L) delay(600L - elapsed)
            if (settings.notificationsEnabled) {
                NotificationHelper.schedulePeriodic(getApplication(), settings.reminderIntervalMinutes)
            }
            _state.value = _state.value.copy(
                isLoading = false,
                db = db,
                settings = settings,
                syncStatus = if (store.isCloudConnected || syncedAi) "☁ Đã lưu trực tuyến" else store.lastSyncMessage,
                selectedDeckId = db.decks.firstOrNull()?.id,
                selectedNoteId = db.lessonNotes.maxByOrNull { it.studyDateMillis }?.id,
                showOnboarding = !settings.hasCompletedOnboarding,
                showAuthScreen = settings.currentUsername.isBlank() && !settings.authSkippedAsGuest,
                pomodoroRemainingSeconds = settings.pomodoroFocusMinutes * 60
            )
            if (!syncedAi && settings.currentUsername.isNotBlank() && !store.isCloudConnected) {
                showToast("Không thể kết nối đến server, vui lòng kiểm tra lại", false)
            }
        }
    }

    fun speakJapanese(text: String, reading: String? = null) {
        val speakText = GeminiParserService.getSpeakableText(text, reading)
        if (!ttsReady || speakText.isBlank()) return
        tts?.setSpeechRate(0.88f)
        tts?.speak(speakText, TextToSpeech.QUEUE_FLUSH, null, "jp_tts")
    }

    fun openKanjiAnalysis(text: String) {
        val list = GeminiParserService.extractUniqueKanji(text)
        if (list.isEmpty()) return
        val first = list.first()
        _state.value = _state.value.copy(kanjiDialogList = list, activeKanji = first)
        loadKanjiAnalysis(first, forceRefresh = false)
    }

    fun selectKanjiTab(kanji: String) {
        if (_state.value.activeKanji == kanji) return
        _state.value = _state.value.copy(activeKanji = kanji)
        loadKanjiAnalysis(kanji, forceRefresh = false)
    }

    fun refreshActiveKanji() {
        val k = _state.value.activeKanji
        if (k.isNotBlank()) loadKanjiAnalysis(k, forceRefresh = true)
    }

    fun closeKanjiAnalysis() {
        _state.value = _state.value.copy(kanjiDialogList = emptyList(), activeKanji = "", kanjiAnalysis = null, kanjiError = null)
    }

    private fun loadKanjiAnalysis(kanji: String, forceRefresh: Boolean) {
        viewModelScope.launch {
            _state.value = _state.value.copy(kanjiLoading = true, kanjiError = null, kanjiAnalysis = null)
            val s = _state.value.settings
            if (!forceRefresh) {
                val cached = withContext(Dispatchers.IO) { store.getKanjiAnalysis(s, kanji) }
                if (cached != null && _state.value.activeKanji == kanji) {
                    _state.value = _state.value.copy(kanjiLoading = false, kanjiAnalysis = cached, kanjiFromCache = true)
                    return@launch
                }
            }
            val (analysis, err) = GeminiParserService.analyzeKanji(s.geminiApiKey, s.geminiModel, kanji)
            if (_state.value.activeKanji != kanji) return@launch
            if (analysis != null) {
                withContext(Dispatchers.IO) { store.saveKanjiAnalysis(s, analysis) }
                _state.value = _state.value.copy(kanjiLoading = false, kanjiAnalysis = analysis, kanjiFromCache = false)
            } else {
                _state.value = _state.value.copy(kanjiLoading = false, kanjiError = err ?: "Không thể phân tích Kanji.")
            }
        }
    }

    fun togglePomodoroSheet(open: Boolean) {
        _state.value = _state.value.copy(showPomodoroSheet = open)
    }

    fun togglePomodoroStartPause() {
        val running = !_state.value.pomodoroRunning
        _state.value = _state.value.copy(pomodoroRunning = running)
        pomodoroJob?.cancel()
        if (running) {
            pomodoroJob = viewModelScope.launch {
                while (_state.value.pomodoroRunning && _state.value.pomodoroRemainingSeconds > 0) {
                    delay(1000L)
                    if (_state.value.pomodoroRunning) {
                        _state.value = _state.value.copy(pomodoroRemainingSeconds = (_state.value.pomodoroRemainingSeconds - 1).coerceAtLeast(0))
                    }
                }
                if (_state.value.pomodoroRunning && _state.value.pomodoroRemainingSeconds == 0) {
                    onPomodoroFinished()
                }
            }
        }
    }

    private fun onPomodoroFinished() {
        val s = _state.value.settings
        val mode = _state.value.pomodoroMode
        if (mode == "focus") {
            val today = SimpleDateFormat("yyyy-MM-dd", Locale.getDefault()).format(Date())
            val sessions = (if (s.pomodoroDate == today) s.pomodoroSessionsToday else 0) + 1
            val updated = s.copy(
                pomodoroDate = today,
                pomodoroSessionsToday = sessions,
                pomodoroTotalSessionsAllTime = s.pomodoroTotalSessionsAllTime + 1
            )
            viewModelScope.launch { withContext(Dispatchers.IO) { store.saveSettings(updated) } }
            val isLong = sessions % 4 == 0
            val nextMode = if (isLong) "long" else "short"
            val nextMins = if (isLong) s.pomodoroLongBreakMinutes else s.pomodoroShortBreakMinutes
            _state.value = _state.value.copy(
                settings = updated,
                pomodoroRunning = false,
                pomodoroMode = nextMode,
                pomodoroRemainingSeconds = nextMins * 60
            )
            showToast("🎉 Hoàn thành $sessions phiên Pomodoro! Nghỉ $nextMins phút nhé.", true)
        } else {
            _state.value = _state.value.copy(
                pomodoroRunning = false,
                pomodoroMode = "focus",
                pomodoroRemainingSeconds = s.pomodoroFocusMinutes * 60
            )
            showToast("⏰ Hết giờ nghỉ! Sẵn sàng cho phiên tập trung mới.", true)
        }
    }

    fun resetPomodoro() {
        pomodoroJob?.cancel()
        val s = _state.value.settings
        val mins = when (_state.value.pomodoroMode) {
            "short" -> s.pomodoroShortBreakMinutes
            "long" -> s.pomodoroLongBreakMinutes
            else -> s.pomodoroFocusMinutes
        }
        _state.value = _state.value.copy(pomodoroRunning = false, pomodoroRemainingSeconds = mins * 60)
    }

    fun selectPomodoroPreset(mode: String, mins: Int) {
        pomodoroJob?.cancel()
        val s = _state.value.settings
        val updated = when (mode) {
            "short" -> s.copy(pomodoroShortBreakMinutes = mins)
            "long" -> s.copy(pomodoroLongBreakMinutes = mins)
            else -> s.copy(pomodoroFocusMinutes = mins)
        }
        viewModelScope.launch { withContext(Dispatchers.IO) { store.saveSettings(updated) } }
        _state.value = _state.value.copy(
            settings = updated,
            pomodoroRunning = false,
            pomodoroMode = mode,
            pomodoroRemainingSeconds = mins * 60
        )
    }

    fun savePomodoroGoals(pGoal: Int, rGoal: Int) {
        val updated = _state.value.settings.copy(
            dailyPomodoroGoal = pGoal.coerceIn(1, 24),
            dailyReviewGoal = rGoal.coerceIn(5, 500)
        )
        viewModelScope.launch { withContext(Dispatchers.IO) { store.saveSettings(updated) } }
        _state.value = _state.value.copy(settings = updated)
        showToast("✅ Đã lưu mục tiêu ngày: ${updated.dailyPomodoroGoal} Pomodoro · ${updated.dailyReviewGoal} lượt ôn.", true)
    }

    fun saveSystemGeminiConfig(apiKey: String, model: String) {
        viewModelScope.launch {
            val (ok, msg) = withContext(Dispatchers.IO) {
                store.saveSystemGeminiConfig(_state.value.settings, apiKey, model)
            }
            if (ok) {
                val refreshed = withContext(Dispatchers.IO) { store.loadSettings() }
                _state.value = _state.value.copy(settings = refreshed)
            }
            showToast(msg, ok)
        }
    }

    fun saveDictionaryWord(item: StudyItem, deckId: String?, newDeckTitle: String?) {
        val now = System.currentTimeMillis()
        val db = _state.value.db
        val targetDeck = if (!deckId.isNullOrBlank()) {
            db.decks.firstOrNull { it.id == deckId }
        } else {
            val title = newDeckTitle?.trim().takeUnless { it.isNullOrBlank() }
                ?: "Từ điển ${SimpleDateFormat("dd/MM/yyyy", Locale.getDefault()).format(Date())}"
            db.decks.firstOrNull { it.title.equals(title, ignoreCase = true) }
        }
        val decks = if (targetDeck != null) db.decks else {
            val title = newDeckTitle?.trim().takeUnless { it.isNullOrBlank() }
                ?: "Từ điển ${SimpleDateFormat("dd/MM/yyyy", Locale.getDefault()).format(Date())}"
            db.decks + StudyDeck(title = title, createdAtMillis = now)
        }
        val finalDeck = targetDeck ?: decks.last()
        val newItem = item.copy(deckId = finalDeck.id, createdAtMillis = now)
        commitDatabaseChange(db.copy(decks = decks, items = db.items + newItem), debounceCloud = false)
        showToast("✅ Đã lưu '${item.term}' vào '${finalDeck.title}'!", true)
    }

    fun startWeakItemsStudy(maxCount: Int = 15) {
        val weak = _state.value.db.items
            .filter { it.wrongCount > 0 || it.status == MasteryStatus.Forgotten }
            .sortedWith(compareByDescending<StudyItem> { it.status == MasteryStatus.Forgotten }.thenByDescending { it.wrongCount })
            .take(maxCount)
        if (weak.isEmpty()) {
            showToast("Chưa có từ yếu nào cần ôn!", true)
            return
        }
        _state.value = _state.value.copy(
            currentTab = MainTab.Arena,
            arenaTitle = "🎯 Ôn nhanh ${weak.size} từ yếu",
            arenaDeck = null,
            arenaItems = weak,
            arenaMode = StudyMode.MultipleChoice
        )
    }

    fun createDeck(title: String, category: DeckCategory) {
        val clean = title.trim()
        if (clean.isBlank()) return
        val deck = StudyDeck(title = clean, category = category)
        val newDb = _state.value.db.copy(decks = _state.value.db.decks + deck)
        _state.value = _state.value.copy(selectedDeckId = deck.id)
        commitDatabaseChange(newDb, debounceCloud = false)
        showToast("✅ Đã tạo bộ thẻ '$clean'!", true)
    }

    fun addItemToDeck(deckId: String, term: String, reading: String, meaning: String, note: String) {
        val item = StudyItem(deckId = deckId, term = term.trim(), reading = reading.trim(), meaning = meaning.trim(), note = note.trim())
        commitDatabaseChange(_state.value.db.copy(items = _state.value.db.items + item), debounceCloud = false)
        showToast("✅ Đã thêm thẻ '$term'!", true)
    }

    fun updateArenaSession(key: String, session: ArenaSessionState) {
        _state.value = _state.value.copy(
            arenaSessions = _state.value.arenaSessions + (key to session)
        )
    }

    fun switchTab(tab: MainTab) {
        if (tab == MainTab.SmartReview) {
            val queue = SpacedRepetitionEngine.buildSmartReviewQueue(_state.value.db.items)
            if (queue.isEmpty()) {
                showToast("Tuyệt vời! Hiện không có từ nào cần ôn.", true)
                return
            }
            _state.value = _state.value.copy(
                currentTab = MainTab.SmartReview,
                arenaTitle = "⚡ Ôn tập thông minh (SRS)",
                arenaDeck = null,
                arenaItems = queue,
                arenaMode = StudyMode.Flashcard
            )
            return
        }
        _state.value = _state.value.copy(currentTab = tab)
    }

    fun selectDeck(deckId: String) {
        _state.value = _state.value.copy(selectedDeckId = deckId)
    }

    fun startDeckStudy(deck: StudyDeck, mode: StudyMode) {
        val items = _state.value.db.items.filter { it.deckId == deck.id }
        if (items.isEmpty()) {
            showToast("Bộ từ này chưa có thẻ nào.", false)
            return
        }
        _state.value = _state.value.copy(
            currentTab = MainTab.Arena,
            arenaTitle = deck.title,
            arenaDeck = deck,
            arenaItems = items,
            arenaMode = mode
        )
    }

    fun switchArenaMode(mode: StudyMode) {
        _state.value = _state.value.copy(arenaMode = mode)
    }

    fun recordItemReview(item: StudyItem, rating: ReviewRating) {
        val now = System.currentTimeMillis()
        val updated = SpacedRepetitionEngine.applyReview(item, rating, now)
        val newItems = _state.value.db.items.map { if (it.id == updated.id) updated else it }
        val newDb = SpacedRepetitionEngine.recordStudyActivity(_state.value.db.copy(items = newItems), now)
        commitDatabaseChange(newDb, debounceCloud = true)
    }

    fun updateDeckBestMatch(deck: StudyDeck, seconds: Double) {
        val newDecks = _state.value.db.decks.map {
            if (it.id == deck.id && (it.bestMatchSeconds == null || seconds < it.bestMatchSeconds)) {
                it.copy(bestMatchSeconds = seconds)
            } else it
        }
        commitDatabaseChange(_state.value.db.copy(decks = newDecks), debounceCloud = false)
    }

    fun saveImportedDeck(title: String, items: List<StudyItem>) {
        val now = System.currentTimeMillis()
        val deck = StudyDeck(title = title, createdAtMillis = now)
        val linked = items.map { it.copy(deckId = deck.id, createdAtMillis = now) }
        val newDb = _state.value.db.copy(
            decks = _state.value.db.decks + deck,
            items = _state.value.db.items + linked
        )
        _state.value = _state.value.copy(selectedDeckId = deck.id, currentTab = MainTab.Library, prefillImportText = "")
        commitDatabaseChange(newDb, debounceCloud = false)
        showToast("✅ Đã lưu bộ '$title' (${items.size} thẻ)!", true)
    }

    fun deleteDeck(deck: StudyDeck) {
        val newDecks = _state.value.db.decks.filterNot { it.id == deck.id }
        val newItems = _state.value.db.items.filterNot { it.deckId == deck.id }
        val newDb = _state.value.db.copy(decks = newDecks, items = newItems)
        _state.value = _state.value.copy(selectedDeckId = newDecks.firstOrNull()?.id)
        commitDatabaseChange(newDb, debounceCloud = false)
        showToast("Đã xóa bộ '${deck.title}'.", true)
    }

    fun deleteItem(item: StudyItem) {
        val newItems = _state.value.db.items.filterNot { it.id == item.id }
        commitDatabaseChange(_state.value.db.copy(items = newItems), debounceCloud = false)
    }

    fun selectNote(noteId: String?) {
        _state.value = _state.value.copy(selectedNoteId = noteId)
    }

    fun saveLessonNote(note: LessonNote) {
        val existing = _state.value.db.lessonNotes
        val updatedList = if (existing.any { it.id == note.id }) {
            existing.map { if (it.id == note.id) note else it }
        } else {
            existing + note
        }
        _state.value = _state.value.copy(selectedNoteId = note.id)
        commitDatabaseChange(_state.value.db.copy(lessonNotes = updatedList), debounceCloud = false)
        showToast("✅ Đã lưu ghi chép bài học!", true)

        val currentSettings = _state.value.settings
        if (currentSettings.googleCalendarAutoSync && GoogleCalendarService.isConnected(currentSettings)) {
            viewModelScope.launch {
                val res = GoogleCalendarService.upsertLessonEvent(note, currentSettings)
                res.onSuccess { (eventId, newToken) ->
                    val syncedNote = note.copy(googleEventId = eventId)
                    val syncedList = _state.value.db.lessonNotes.map { if (it.id == syncedNote.id) syncedNote else it }
                    if (!newToken.isNullOrBlank() && newToken != currentSettings.googleAccessToken) {
                        val updSettings = currentSettings.copy(googleAccessToken = newToken)
                        withContext(Dispatchers.IO) { store.saveSettings(updSettings) }
                        _state.value = _state.value.copy(settings = updSettings)
                    }
                    commitDatabaseChange(_state.value.db.copy(lessonNotes = syncedList), debounceCloud = true)
                }
            }
        }
    }

    fun deleteLessonNote(note: LessonNote) {
        val updatedList = _state.value.db.lessonNotes.filterNot { it.id == note.id }
        val nextId = updatedList.maxByOrNull { it.studyDateMillis }?.id
        _state.value = _state.value.copy(selectedNoteId = nextId)
        commitDatabaseChange(_state.value.db.copy(lessonNotes = updatedList), debounceCloud = false)
        showToast("Đã xóa buổi học.", true)

        if (note.googleEventId.isNotBlank()) {
            val currentSettings = _state.value.settings
            viewModelScope.launch {
                GoogleCalendarService.deleteLessonEvent(note.googleEventId, currentSettings)
            }
        }
    }

    fun connectGoogleCalendar(clientId: String, clientSecret: String) {
        viewModelScope.launch {
            showToast("Đang mở trình duyệt để xác thực Google Calendar...", true)
            val res = GoogleCalendarService.connectOAuth(getApplication(), clientId, clientSecret)
            res.onSuccess { (access, refresh) ->
                val updated = _state.value.settings.copy(
                    googleClientId = clientId.trim(),
                    googleClientSecret = clientSecret.trim(),
                    googleAccessToken = access,
                    googleRefreshToken = refresh.ifBlank { _state.value.settings.googleRefreshToken }
                )
                withContext(Dispatchers.IO) { store.saveSettings(updated) }
                _state.value = _state.value.copy(settings = updated)
                showToast("✅ Đã kết nối Google Calendar thành công!", true)
            }.onFailure { err ->
                showToast("❌ Lỗi Google Calendar: ${err.message}", false)
            }
        }
    }

    fun disconnectGoogleCalendar() {
        val updated = _state.value.settings.copy(googleAccessToken = "", googleRefreshToken = "")
        viewModelScope.launch {
            withContext(Dispatchers.IO) { store.saveSettings(updated) }
            _state.value = _state.value.copy(settings = updated)
            showToast("Đã ngắt kết nối Google Calendar.", true)
        }
    }

    fun pushNoteToGoogleCalendar(note: LessonNote) {
        val currentSettings = _state.value.settings
        if (!GoogleCalendarService.isConnected(currentSettings)) {
            GoogleCalendarService.openQuickCalendarTemplate(getApplication(), note)
            showToast("Chưa kết nối OAuth — đang mở nhanh Google Calendar.", true)
            return
        }
        viewModelScope.launch {
            val res = GoogleCalendarService.upsertLessonEvent(note, currentSettings)
            res.onSuccess { (eventId, newToken) ->
                val syncedNote = note.copy(googleEventId = eventId)
                val syncedList = _state.value.db.lessonNotes.map { if (it.id == syncedNote.id) syncedNote else it }
                if (!newToken.isNullOrBlank() && newToken != currentSettings.googleAccessToken) {
                    val updSettings = currentSettings.copy(googleAccessToken = newToken)
                    withContext(Dispatchers.IO) { store.saveSettings(updSettings) }
                    _state.value = _state.value.copy(settings = updSettings)
                }
                commitDatabaseChange(_state.value.db.copy(lessonNotes = syncedList), debounceCloud = false)
                showToast("☁ Đã đẩy lịch học lên Google Calendar!", true)
            }.onFailure { err ->
                showToast("❌ Không đẩy được lên Google: ${err.message}", false)
            }
        }
    }

    fun sendNoteTextToAi(text: String) {
        _state.value = _state.value.copy(prefillImportText = text, currentTab = MainTab.Import)
        showToast("✨ Đã chuyển nội dung sang Nhập AI!", true)
    }

    fun completeOnboarding(enteredApiKey: String?) {
        val updated = _state.value.settings.copy(
            hasCompletedOnboarding = true,
            geminiApiKey = enteredApiKey ?: _state.value.settings.geminiApiKey
        )
        store.saveSettings(updated)
        _state.value = _state.value.copy(settings = updated, showOnboarding = false)
    }

    fun replayOnboarding() {
        _state.value = _state.value.copy(showOnboarding = true)
    }

    fun openAuthScreen() {
        _state.value = _state.value.copy(showAuthScreen = true, authError = null)
    }

    fun login(usernameOrEmail: String, password: String) {
        viewModelScope.launch {
            _state.value = _state.value.copy(isAuthBusy = true, authError = null)
            val res = withContext(Dispatchers.IO) { authService.login(usernameOrEmail, password) }
            if (res.success) {
                val updated = withContext(Dispatchers.IO) { store.loadSettings() }
                val syncedDb = withContext(Dispatchers.IO) { store.loadDatabase() }
                _state.value = _state.value.copy(
                    isAuthBusy = false,
                    showAuthScreen = false,
                    settings = updated,
                    db = syncedDb,
                    syncStatus = store.lastSyncMessage,
                    selectedDeckId = syncedDb.decks.firstOrNull()?.id,
                    selectedNoteId = syncedDb.lessonNotes.maxByOrNull { it.studyDateMillis }?.id,
                    authError = null
                )
                showToast("${res.message} (${store.lastSyncMessage})", true)
            } else {
                _state.value = _state.value.copy(isAuthBusy = false, authError = res.message)
            }
        }
    }

    fun register(username: String, fullName: String, email: String, password: String) {
        viewModelScope.launch {
            _state.value = _state.value.copy(isAuthBusy = true, authError = null)
            val res = withContext(Dispatchers.IO) { authService.register(username, fullName, email, password) }
            if (res.success) {
                val updated = withContext(Dispatchers.IO) { store.loadSettings() }
                val syncedDb = withContext(Dispatchers.IO) { store.loadDatabase() }
                _state.value = _state.value.copy(
                    isAuthBusy = false,
                    showAuthScreen = false,
                    settings = updated,
                    db = syncedDb,
                    syncStatus = store.lastSyncMessage,
                    selectedDeckId = syncedDb.decks.firstOrNull()?.id,
                    selectedNoteId = syncedDb.lessonNotes.maxByOrNull { it.studyDateMillis }?.id,
                    authError = null
                )
                showToast("${res.message} (${store.lastSyncMessage})", true)
            } else {
                _state.value = _state.value.copy(isAuthBusy = false, authError = res.message)
            }
        }
    }

    fun logout() {
        viewModelScope.launch {
            val updated = withContext(Dispatchers.IO) { authService.logout() }
            val localDb = withContext(Dispatchers.IO) { store.loadDatabase() }
            _state.value = _state.value.copy(
                settings = updated,
                db = localDb,
                syncStatus = store.lastSyncMessage,
                showAuthScreen = true,
                authError = null
            )
            showToast("Đã đăng xuất.", true)
        }
    }

    fun continueAsGuest() {
        viewModelScope.launch {
            val updated = withContext(Dispatchers.IO) { authService.continueAsGuest() }
            val localDb = withContext(Dispatchers.IO) { store.loadDatabase() }
            _state.value = _state.value.copy(
                settings = updated,
                db = localDb,
                syncStatus = store.lastSyncMessage,
                showAuthScreen = false,
                authError = null
            )
            showToast("Chế độ Khách: dữ liệu chỉ lưu cục bộ.", true)
        }
    }

    fun updateThemeMode(mode: AppThemeMode) {
        val updated = _state.value.settings.copy(themeMode = mode)
        store.saveSettings(updated)
        _state.value = _state.value.copy(settings = updated)
    }

    fun saveSettings(newSettings: AppSettings) {
        viewModelScope.launch {
            withContext(Dispatchers.IO) { store.saveSettings(newSettings) }
            if (newSettings.notificationsEnabled) {
                NotificationHelper.schedulePeriodic(getApplication(), newSettings.reminderIntervalMinutes)
            }
            val reloadedDb = withContext(Dispatchers.IO) { store.loadDatabase() }
            _state.value = _state.value.copy(
                settings = newSettings,
                db = reloadedDb,
                syncStatus = store.lastSyncMessage
            )
            showToast("✅ Đã lưu cài đặt (${store.lastSyncMessage})", true)
        }
    }

    fun testMongoConnection(uri: String, dbName: String) {
        viewModelScope.launch {
            val (ok, msg) = withContext(Dispatchers.IO) { store.testMongoConnection(uri, dbName) }
            showToast(msg, ok)
        }
    }

    fun reloadFromMongo() {
        if (_state.value.settings.currentUsername.isBlank()) {
            showToast("🔒 Bạn đang ở chế độ Khách. Hãy đăng nhập để đồng bộ MongoDB!", false)
            return
        }
        viewModelScope.launch {
            val reloadedDb = withContext(Dispatchers.IO) { store.loadDatabase() }
            _state.value = _state.value.copy(
                db = reloadedDb,
                syncStatus = store.lastSyncMessage,
                selectedDeckId = _state.value.selectedDeckId?.takeIf { id -> reloadedDb.decks.any { it.id == id } }
                    ?: reloadedDb.decks.firstOrNull()?.id,
                selectedNoteId = _state.value.selectedNoteId?.takeIf { id -> reloadedDb.lessonNotes.any { it.id == id } }
                    ?: reloadedDb.lessonNotes.maxByOrNull { it.studyDateMillis }?.id
            )
            showToast("🔄 Đã làm mới dữ liệu (${store.lastSyncMessage})", store.isCloudConnected)
        }
    }

    fun testStudyReminder(leadMinutes: Int, template: String) {
        val body = (template.ifBlank { "Sắp đến giờ học \"{title}\" lúc {time} (còn {minutes} phút)!" })
            .replace("{title}", "Buổi học N3 — Ngữ pháp & Kanji")
            .replace("{time}", "19:30")
            .replace("{minutes}", leadMinutes.toString())
            .replace("{prep}", "Giáo trình & Bút highlight")
        NotificationHelper.showNotification(getApplication(), 2001, "MăngJP — Sắp đến giờ học (Test)", body)
        showToast("🔔 Đã gửi thông báo thử!", true)
    }

    fun testSrsReminder() {
        val summary = SpacedRepetitionEngine.getDueSummary(_state.value.db.items)
        NotificationHelper.showNotification(
            getApplication(),
            2002,
            "MăngJP — Nhắc ôn tập tiếng Nhật",
            "Bạn có ${summary.forgottenCount} từ chưa nhớ và ${summary.memorizedDueCount} từ đến hạn ôn (SRS)!"
        )
        showToast("🔔 Đã gửi thông báo ôn từ!", true)
    }

    fun showToast(message: String, isSuccess: Boolean) {
        toastJob?.cancel()
        _state.value = _state.value.copy(toastMessage = message, toastIsSuccess = isSuccess)
        toastJob = viewModelScope.launch {
            delay(3000)
            _state.value = _state.value.copy(toastMessage = null)
        }
    }

    private fun commitDatabaseChange(newDb: MangJpDatabase, debounceCloud: Boolean) {
        _state.value = _state.value.copy(db = newDb)
        cloudSyncJob?.cancel()
        cloudSyncJob = viewModelScope.launch(Dispatchers.IO) {
            store.saveDatabaseLocalOnly(newDb)
            if (debounceCloud) delay(350)
            store.saveDatabase(newDb)
            _state.value = _state.value.copy(syncStatus = store.lastSyncMessage)
        }
    }

    override fun onCleared() {
        tts?.shutdown()
        super.onCleared()
    }
}
