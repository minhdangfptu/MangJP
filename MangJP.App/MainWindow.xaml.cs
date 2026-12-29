using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MangJP.App.Services;
using MangJP.App.Views;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem = System.Windows.Controls.MenuItem;

namespace MangJP.App;

public partial class MainWindow : Window
{
    private const string CurrentAppVersion = "MDJP_Ver_1.12.13";
    private bool _dashboardDirty;
    private bool _hasPendingSave;
    private readonly DatabaseStore _store;
    private readonly GoogleCalendarService _gcal = new();
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3.2) };
    private readonly DispatcherTimer _pomodoroTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string _pomodoroMode = "focus"; // focus | short | long
    private int _pomodoroRemainingSeconds = 25 * 60;
    private bool _pomodoroRunning;
    private CancellationTokenSource? _cloudSaveCts;

    private MangJpDatabase _db = new();
    private AppSettings _settings = new();
    private string? _selectedDeckId;
    private string _activeFilter = "All";
    private bool _allowRealClose;
    private bool _isSidebarCollapsed;
    private bool _isLoadingSettings;
    private bool _isSavingAction;
    private string? _toastFilePath;

    public MainWindow(DatabaseStore store, MangJpDatabase? preloadedDb = null)
    {
        _store = store;
        InitializeComponent();

        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastBanner.Visibility = Visibility.Collapsed;
        };

        ImportView.GetSettings = () => _settings;
        ImportView.GetExistingItems = () => _db.Items;
        ImportView.ShowToast = ShowToast;
        ImportView.OnDeckSaved = HandleDeckSaved;
        ImportView.OnAiUsageRecorded = HandleAiUsageRecorded;

        SolverView.GetSettings = () => _settings;
        SolverView.ShowToast = ShowToast;
        SolverView.OnAiUsageRecorded = HandleAiUsageRecorded;

        DictionaryView.GetSettings = () => _settings;
        DictionaryView.GetExistingItems = () => _db.Items;
        DictionaryView.GetExistingDecks = () => _db.Decks;
        DictionaryView.OnSaveWord = HandleDictionaryWordSaved;
        DictionaryView.OnAnalyzeKanjiRequested = OpenKanjiAnalysis;
        DictionaryView.ShowToast = ShowToast;

        WritingView.OnAnalyzeKanjiRequested = OpenKanjiAnalysis;

        _pomodoroTimer.Tick += OnPomodoroTick;

        ArenaView.GetSettings = () => _settings;
        ArenaView.OnAiUsageRecorded = HandleAiUsageRecorded;
        ArenaView.OnItemUpdated = HandleItemUpdated;
        ArenaView.ShowToast = ShowToast;
        ArenaView.OnItemReviewed = HandleItemReviewed;
        ArenaView.OnMatchBestTime = HandleMatchBestTime;
        ArenaView.OnRequestBackToLibrary = () => SwitchTab("Library");

        NotesView.GetSettings = () => _settings;
        NotesView.ShowToast = ShowToast;
        NotesView.OnSaveNoteRequested = HandleSaveLessonNote;
        NotesView.OnDeleteNoteRequested = HandleDeleteLessonNote;
        NotesView.OnAiUsageRecorded = HandleAiUsageRecorded;
        NotesView.OnLookupDictionaryRequested = LookupTermInDictionary;
        NotesView.OnSendTextToAiRequested = text =>
        {
            ImportView.LoadTextForAi(text);
            SwitchTab("Import");
            ShowToast("✨ Đã chuyển nội dung ghi chép sang Nhập AI!", true);
        };

        DashboardView.OnSyncNowRequested = async () => await SyncNowAsync();
        DashboardView.OnStartWeakStudyRequested = StartWeakItemsSession;

        PortabilityView.ShowToast = ShowToast;
        PortabilityView.ShowExportToast = ShowExportToast;
        PortabilityView.OnImportRowsRequested = HandleImportRowsAsync;
        PortabilityView.OnImportBackupRequested = HandleImportBackupAsync;

        GuideView.OnNavigateToTab = tab =>
        {
            if (tab == "SmartReview") OpenSmartReview();
            else SwitchTab(tab);
        };

        SupportView.ShowToast = ShowToast;
        SupportView.OnReplayTourRequested = () => OnboardingView.StartTour(_settings.GeminiApiKey, _settings.MongoConnectionString, _settings.MongoDatabaseName);
        SupportView.OnOpenGuideRequested = () => SwitchTab("Guide");
        SupportView.OnTestMongoRequested = () => _store.TestMongoConnectionAsync(_settings.MongoConnectionString, _settings.MongoDatabaseName);
        SupportView.OnSubmitTicketRequested = (cat, title, desc, diag) => _store.SubmitSupportTicketAsync(_settings, cat, title, desc, diag);

        AdminView.ShowToast = ShowToast;
        AdminView.OnTestMongoRequested = () => _store.TestMongoConnectionAsync(_settings.MongoConnectionString, _settings.MongoDatabaseName);
        AdminView.OnOpenSettingsRequested = () => SwitchTab("Settings");
        AdminView.OnSystemGeminiSaved = (apiKey, model) =>
        {
            _settings.GeminiApiKey = apiKey;
            _settings.GeminiModel = model;
            _isLoadingSettings = true;
            try
            {
                ApiKeyBox.Text = FormatMaskedApiKey(apiKey);
                ModelComboBox.Text = model;
            }
            finally
            {
                _isLoadingSettings = false;
            }
            UpdateSaveSettingsButtonVisibility();
        };
        AdminView.OnMongoConfigSaved = async (uri, dbName) =>
        {
            _settings.MongoConnectionString = uri;
            _settings.MongoDatabaseName = dbName;
            _isLoadingSettings = true;
            try
            {
                MongoUriBox.Text = uri;
                MongoDbNameBox.Text = dbName;
            }
            finally
            {
                _isLoadingSettings = false;
            }
            UpdateSaveSettingsButtonVisibility();
            await SyncSystemGeminiFromDbAsync();
            var synced = await Task.Run(() => _store.LoadDatabase());
            ReloadAll(synced);
        };

        CalendarView.ShowToast = ShowToast;
        CalendarView.OnAddOrUpdateNoteRequested = HandleCalendarNoteUpsert;
        CalendarView.OnDeleteNoteRequested = HandleDeleteLessonNote;
        CalendarView.OnOpenNoteEditorRequested = note =>
        {
            NotesView.SelectNote(note);
            SwitchTab("Notes");
        };
        CalendarView.OnOpenSettingsRequested = () => SwitchTab("Settings");

        OnboardingView.OnCompleted = (enteredApiKey, enteredMongoUri, enteredMongoDb) =>
        {
            _settings.HasCompletedOnboarding = true;
            if (!string.IsNullOrWhiteSpace(enteredApiKey))
            {
                _settings.GeminiApiKey = enteredApiKey;
                ApiKeyBox.Text = enteredApiKey;
            }
            if (!string.IsNullOrWhiteSpace(enteredMongoUri))
            {
                _settings.MongoConnectionString = enteredMongoUri;
                MongoUriBox.Text = enteredMongoUri;
            }
            if (!string.IsNullOrWhiteSpace(enteredMongoDb))
            {
                _settings.MongoDatabaseName = enteredMongoDb;
                MongoDbNameBox.Text = enteredMongoDb;
            }
            _store.SaveSettings(_settings);
            UpdateSaveSettingsButtonVisibility();
            if (!string.IsNullOrWhiteSpace(enteredMongoUri) && !string.IsNullOrWhiteSpace(_settings.CurrentUsername))
                _ = SyncNowAsync();
            ShowToast("🌸 Chào mừng bạn đến với MăngJP! Chúc bạn học tốt!", true);
        };

        WireSettingsDirtyTracking();
        ReloadAll(preloadedDb);
        SwitchTab("Dashboard");
        SwitchSettingsSubTab(IsAdminSession() ? "Ai" : "Cloud");

        if (!_settings.HasCompletedOnboarding)
        {
            OnboardingView.StartTour(_settings.GeminiApiKey, _settings.MongoConnectionString, _settings.MongoDatabaseName);
        }

        Loaded += (_, _) =>
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, async () =>
            {
                await AutoConnectDefaultMongoOnStartupAsync();
                if (!string.IsNullOrWhiteSpace(_settings.CurrentUsername) && _settings.HasCompletedOnboarding)
                {
                    await PromptMongoSyncAfterInstallIfNeededAsync();
                }
                await CheckForAppUpdateAsync(silent: true);
            });
        };
    }

    private bool _isCheckingUpdate;

    private async void OnCheckUpdateClick(object sender, RoutedEventArgs e)
    {
        SettingsCheckUpdateBtn.IsEnabled = false;
        try
        {
            await CheckForAppUpdateAsync(silent: false);
        }
        finally
        {
            SettingsCheckUpdateBtn.IsEnabled = true;
        }
    }

    private async Task CheckForAppUpdateAsync(bool silent)
    {
        if (_isCheckingUpdate) return;
        _isCheckingUpdate = true;
        try
        {
            var (ok, update, err) = await AppUpdateService.CheckForUpdateAsync(CurrentAppVersion);
            if (!ok)
            {
                if (!silent)
                    ShowToast(err ?? "Không kiểm tra được phiên bản mới.", false);
                return;
            }

            if (update == null)
            {
                if (!silent)
                    ShowToast($"✅ Bạn đang dùng phiên bản mới nhất ({CurrentAppVersion})!", true);
                return;
            }

            var dlg = new UpdateDialog(this, CurrentAppVersion, update, () =>
            {
                Dispatcher.BeginInvoke(() => ((App)System.Windows.Application.Current).CleanupAndShutdown());
            });
            dlg.ShowDialog();
        }
        catch (Exception ex)
        {
            if (!silent)
                ShowToast($"Lỗi kiểm tra cập nhật: {ex.Message}", false);
        }
        finally
        {
            _isCheckingUpdate = false;
        }
    }

    private async Task AutoConnectDefaultMongoOnStartupAsync()
    {
        if (!DatabaseStore.IsValidMongoUri(_settings.MongoConnectionString))
        {
            string embedded = DatabaseStore.GetEmbeddedMongoConnectionString();
            if (DatabaseStore.IsValidMongoUri(embedded))
            {
                _settings.MongoConnectionString = embedded;
                _store.SaveSettings(_settings);
                MongoUriBox.Text = embedded;
            }
            else
            {
                RefreshAuthMongoUi();
                return;
            }
        }

        var (ok, msg) = await _store.TestMongoConnectionAsync(_settings.MongoConnectionString, _settings.MongoDatabaseName);
        if (ok)
        {
            await SyncSystemGeminiFromDbAsync();
            if (AuthMongoPanel.Visibility == Visibility.Visible)
            {
                AuthMongoHeaderText.Text = "☁ Đã kết nối CSDL Cloud (MongoDB)";
                AuthMongoHeaderText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
                AuthMongoStatusText.Text = "✅ Kết nối thành công";
                AuthMongoStatusText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
                AuthMongoStatusText.Visibility = Visibility.Visible;
            }
            return;
        }

        string err = "❌ Không thể kết nối đến server, vui lòng kiểm tra lại";
        if (AuthOverlay.Visibility == Visibility.Visible)
        {
            AuthErrorText.Text = err;
            AuthErrorText.Visibility = Visibility.Visible;
        }
        ShowToast(err, false);
    }

    private async Task SyncSystemGeminiFromDbAsync()
    {
        var (synced, _, _) = await _store.SyncSystemGeminiConfigAsync(_settings);
        if (!synced) return;
        _isLoadingSettings = true;
        try
        {
            ApiKeyBox.Text = FormatMaskedApiKey(_settings.GeminiApiKey);
            ModelComboBox.Text = _settings.GeminiModel;
        }
        finally
        {
            _isLoadingSettings = false;
        }
        UpdateSaveSettingsButtonVisibility();
    }

    private static string FormatMaskedApiKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return string.Empty;
        string trimmed = key.Trim();
        if (trimmed.Length <= 10)
            return "✅ Đã được Admin cấu hình từ DB";
        return $"{trimmed[..6]}••••••••{trimmed[^4..]} (Admin DB)";
    }

    public void ShowAndActivate(bool skipReload = false)
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Maximized;
        Activate();
        if (!skipReload)
            ReloadAll();
    }

    public void ForceClose()
    {
        _allowRealClose = true;
        Close();
    }

    public void OpenSmartReview()
    {
        SwitchTab("SmartReview");
        ArenaView.ShowSmartReviewDeckPicker(_db.Decks, _db.Items);
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        ArenaView.PauseActiveSession();
        FlushPendingSave();
        if (_allowRealClose) return;
        // Exit completely when clicking X (no background tray process left behind)
        _allowRealClose = true;
        Dispatcher.BeginInvoke(() => ((App)System.Windows.Application.Current).CleanupAndShutdown());
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e) => UpdateChromeForWindowState();

    private void OnWindowStateChanged(object? sender, EventArgs e) => UpdateChromeForWindowState();

    private void UpdateChromeForWindowState()
    {
        bool isMax = WindowState == WindowState.Maximized;
        if (RootChromeGrid != null)
        {
            // Compensate for Windows borderless maximized invisible resize frame (7-8px on all sides)
            var t = isMax ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
            RootChromeGrid.Margin = isMax
                ? new Thickness(Math.Max(7, t.Left + 3), Math.Max(7, t.Top + 3), Math.Max(7, t.Right + 3), Math.Max(7, t.Bottom + 3))
                : new Thickness(0);
        }
        if (MaximizeRestoreBtn != null)
        {
            MaximizeRestoreBtn.Content = isMax
                ? "\uE923" // Restore glyph
                : "\uE922"; // Maximize glyph
        }
    }

    private void OnMinimizeWindowClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeRestoreWindowClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseWindowClick(object sender, RoutedEventArgs e) => Close();

    private void OnTitleMenuWorkspaceClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var menu = new ContextMenu { PlacementTarget = btn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void AddTabItem(string label, string tab)
        {
            var mi = new MenuItem { Header = label };
            mi.Click += (_, _) => SwitchTab(tab);
            menu.Items.Add(mi);
        }
        AddTabItem("Tổng quan học tập", "Dashboard");
        AddTabItem("Thư viện & Bộ từ", "Library");
        AddTabItem("Ôn tập thông minh", "SmartReview");
        AddTabItem("Luyện viết Kana/Kanji", "Writing");
        AddTabItem("Nhập AI (Ảnh / Chữ)", "Import");
        AddTabItem("Giải bài tập AI", "Solver");
        AddTabItem("Từ điển Nhật - Việt", "Dictionary");
        AddTabItem("Ghi chép bài học", "Notes");
        AddTabItem("Lịch học", "Calendar");
        menu.Items.Add(new Separator());
        AddTabItem("Cài đặt & Hệ thống", "Settings");
        menu.IsOpen = true;
    }

    private void OnTitleMenuViewClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var menu = new ContextMenu { PlacementTarget = btn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var toggleSidebar = new MenuItem { Header = "Thu gọn / Mở rộng thanh bên" };
        toggleSidebar.Click += (_, _) => OnToggleSidebarClick(this, new RoutedEventArgs());
        menu.Items.Add(toggleSidebar);
        menu.Items.Add(new Separator());
        foreach (var (label, mode) in new[] { ("Chế độ Sáng (Light)", AppThemeMode.Light), ("Chế độ Tối (Dark)", AppThemeMode.Dark), ("Theo hệ thống", AppThemeMode.System) })
        {
            var mi = new MenuItem { Header = label, IsChecked = _settings.ThemeMode == mode };
            mi.Click += (_, _) =>
            {
                _settings.ThemeMode = mode;
                _store.SaveSettings(_settings);
                ThemeManager.ApplyTheme(mode);
                ((App)System.Windows.Application.Current).RefreshTrayTheme(mode);
                UpdateThemeButtons();
                NotesView.RefreshThemeColors();
                RefreshDashboard();
            };
            menu.Items.Add(mi);
        }
        menu.IsOpen = true;
    }

    private void OnTitleMenuDataClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var menu = new ContextMenu { PlacementTarget = btn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var syncItem = new MenuItem { Header = "☁ Đồng bộ dữ liệu ngay" };
        syncItem.Click += async (_, _) => await SyncNowAsync();
        var importAiItem = new MenuItem { Header = "✨ Nhập AI (Ảnh / Chữ)" };
        importAiItem.Click += (_, _) => SwitchTab("Import");
        var solverItem = new MenuItem { Header = "🧠 Giải bài tập AI" };
        solverItem.Click += (_, _) => SwitchTab("Solver");
        var exportItem = new MenuItem { Header = "⇄ Nhập / Xuất dữ liệu" };
        exportItem.Click += (_, _) => SwitchTab("DataTransfer");
        menu.Items.Add(syncItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(importAiItem);
        menu.Items.Add(solverItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exportItem);
        menu.IsOpen = true;
    }

    private void OnTitleMenuHelpClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var menu = new ContextMenu { PlacementTarget = btn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var guideItem = new MenuItem { Header = "📖 Hướng dẫn sử dụng" };
        guideItem.Click += (_, _) => SwitchTab("Guide");
        var settingsItem = new MenuItem { Header = "⚙ Cài đặt & Server" };
        settingsItem.Click += (_, _) => SwitchTab("Settings");
        var checkUpdateItem = new MenuItem { Header = "🔄 Kiểm tra cập nhật..." };
        checkUpdateItem.Click += async (_, _) => await CheckForAppUpdateAsync(silent: false);
        var verItem = new MenuItem { Header = $"ℹ Phiên bản {CurrentAppVersion}", IsEnabled = false };
        menu.Items.Add(guideItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(checkUpdateItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(verItem);
        menu.IsOpen = true;
    }

    private void OnTitleMenuWindowClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var menu = new ContextMenu { PlacementTarget = btn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var minItem = new MenuItem { Header = "Thu nhỏ" };
        minItem.Click += (_, _) => WindowState = WindowState.Minimized;
        var maxItem = new MenuItem { Header = WindowState == WindowState.Maximized ? "Khôi phục kích thước" : "Phóng to" };
        maxItem.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        var exitItem = new MenuItem { Header = "Thoát MăngJP" };
        exitItem.Click += (_, _) => Close();
        menu.Items.Add(minItem);
        menu.Items.Add(maxItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exitItem);
        menu.IsOpen = true;
    }

    private void ReloadAll(MangJpDatabase? preloadedDb = null)
    {
        _db = preloadedDb ?? _store.LoadDatabase();
        _settings = _store.LoadSettings();
        if (_settings.EnsureAiUsageDate())
            _store.SaveSettings(_settings);
        RefreshAiUsageCard();

        _isLoadingSettings = true;
        try
        {
            UpdateThemeButtons();
            ApiKeyBox.Text = FormatMaskedApiKey(_settings.GeminiApiKey);
            ModelComboBox.Text = _settings.GeminiModel;
            MongoUriBox.Text = _settings.MongoConnectionString;
            MongoDbNameBox.Text = _settings.MongoDatabaseName;
            NotificationsCheckBox.IsChecked = _settings.NotificationsEnabled;
            ReminderIntervalBox.Text = _settings.ReminderIntervalMinutes.ToString();
            StartupCheckBox.IsChecked = _settings.StartWithWindows;
            GoogleClientIdBox.Text = _settings.GoogleClientId;
            GoogleClientSecretBox.Text = _settings.GoogleClientSecret;
            GoogleCalendarIdBox.Text = _settings.GoogleCalendarId;
            GoogleReminderBox.Text = _settings.GoogleReminderMinutes.ToString();
            GoogleAutoSyncCheckBox.IsChecked = _settings.GoogleCalendarAutoSync;
            StudyReminderEnabledCheckBox.IsChecked = _settings.StudyTimeReminderEnabled;
            StudyLeadMinutesBox.Text = _settings.StudyTimeReminderLeadMinutes.ToString();
            StudyReminderTemplateBox.Text = _settings.StudyTimeReminderTemplate;
            SettingsGoogleStatusText.Text = GoogleCalendarService.IsConnected(_settings) ? "✅ Đã kết nối Google Calendar" : "⚪ Chưa kết nối";
            HeaderSyncText.Text = _store.IsCloudConnected ? "☁ Đã lưu trực tuyến" : "💾 Lưu trên máy";
            UpdateSyncBadgeUi();
            UpdateAuthUi();
        }
        finally
        {
            _isLoadingSettings = false;
        }
        UpdateSaveSettingsButtonVisibility();

        if (_selectedDeckId == null || _db.Decks.All(d => d.Id != _selectedDeckId))
            _selectedDeckId = _db.Decks.FirstOrDefault()?.Id;

        RefreshDashboard();
    }

    private void RefreshDashboard()
    {
        var now = DateTime.Now;
        var summary = SpacedRepetitionEngine.GetDueSummary(_db.Items, now);

        int reviewsToday = _db.ReviewsTodayDate?.Date == now.Date ? _db.TotalReviewsToday : 0;
        HeaderStreakText.Text = $"{_db.DailyStreak} ngày";
        SidebarTodayText.Text = $"Hôm nay: {reviewsToday} lượt ôn";
        HeaderDueText.Text = summary.TotalDueCount.ToString();
        NavDeckCountText.Text = _db.Decks.Count.ToString();
        NavNotesCountText.Text = _db.LessonNotes.Count.ToString();
        ImportView.SetExistingDecks(_db.Decks);
        DictionaryView.SetExistingDecks(_db.Decks);
        NavDueBadge.Visibility = summary.TotalDueCount > 0 ? Visibility.Visible : Visibility.Collapsed;

        StatForgottenText.Text = summary.NewCount.ToString();
        StatTotalText.Text = summary.LearningCount.ToString();
        StatDueText.Text = summary.TotalDueCount.ToString();
        StatMasteredText.Text = summary.MasteredCount.ToString();

        if (summary.TotalDueCount > 0)
        {
            DueBanner.Visibility = Visibility.Visible;
            DueBannerTitle.Text = $"🔔 Bạn có {summary.ForgottenCount} từ chưa nhớ & {summary.MemorizedDueCount} từ đến hạn ôn lại!";
            DueBannerSub.Text = "Hệ thống ôn tập thông minh tự động ưu tiên các từ hay quên trước.";
        }
        else
        {
            DueBanner.Visibility = Visibility.Collapsed;
        }

        UpdateSyncBadgeUi();
        UpdateFilterChips();
        RenderDecksList();
        RenderItemsList();
        NotesView.LoadNotes(_db.LessonNotes);
        CalendarView.LoadData(_db.LessonNotes, _settings);
        DashboardView.LoadData(_db, _settings, _store.IsCloudConnected, _store.LastSyncMessage);
        WritingView.LoadData(_db.Decks, _db.Items);
        PortabilityView.LoadData(_db);
        SupportView.LoadData(CurrentAppVersion, _db, _settings, _store.IsCloudConnected, _store.LastSyncMessage);
        bool isAdmin = IsAdminSession();
        NavAdminBtn.Visibility = isAdmin ? Visibility.Visible : Visibility.Collapsed;
        SetTabAiBtn.Visibility = isAdmin ? Visibility.Visible : Visibility.Collapsed;
        MongoConfigFieldsPanel.Visibility = isAdmin ? Visibility.Visible : Visibility.Collapsed;
        AdminView.Initialize(_store, _settings, CurrentAppVersion);
        if (!isAdmin && SettingsPanelAi.Visibility == Visibility.Visible)
            SwitchSettingsSubTab("Cloud");
        RefreshAiUsageCard();
        RefreshPomodoroUi();
        if (!isAdmin && AdminView.Visibility == Visibility.Visible)
            SwitchTab("Dashboard");
    }

    private bool IsAdminSession() =>
        string.Equals(_settings.CurrentUsername, AuthService.BuiltInAdminUsername, StringComparison.OrdinalIgnoreCase);

    private void UpdateSyncBadgeUi()
    {
        bool loggedIn = !string.IsNullOrWhiteSpace(_settings.CurrentUsername);
        if (!loggedIn)
        {
            HeaderSyncText.Text = "💾 Lưu trên máy (Khách)";
            HeaderSyncText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        }
        else if (_store.IsCloudConnected)
        {
            HeaderSyncText.Text = "☁ Đã lưu trực tuyến";
            HeaderSyncText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
        }
        else
        {
            HeaderSyncText.Text = "⚠ Chưa đồng bộ trực tuyến";
            HeaderSyncText.SetResourceReference(TextBlock.ForegroundProperty, "WarningFg");
        }
    }

    private void RenderDecksList()
    {
        DecksListPanel.Children.Clear();
        var now = DateTime.Now;

        if (_db.Decks.Count == 0)
        {
            DecksListPanel.Children.Add(new TextBlock
            {
                Text = "Chưa có bộ từ nào. Hãy bấm 'Nhập AI' để tạo bộ từ đầu tiên!",
                Foreground = (Brush)FindResource("TextMuted"),
                FontSize = 13,
                Margin = new Thickness(4, 16, 0, 0)
            });
            return;
        }

        var filteredDecks = _db.Decks.AsEnumerable();
        string deckQuery = DeckSearchBox?.Text ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(deckQuery))
        {
            filteredDecks = filteredDecks.Where(d => VietnameseSearchHelper.MatchesQuery(deckQuery, d.Title, d.Description));
        }

        int catFilter = DeckCategoryFilterCombo?.SelectedIndex ?? 0;
        if (catFilter is >= 1 and <= 4)
        {
            var targetCat = (DeckCategory)(catFilter - 1);
            filteredDecks = filteredDecks.Where(d => d.Category == targetCat);
        }

        int weekFilter = DeckWeekFilterCombo?.SelectedIndex ?? 0;
        if (weekFilter == 1 || weekFilter == 2)
        {
            int diff = (7 + (DateTime.Today.DayOfWeek - DayOfWeek.Monday)) % 7;
            DateTime startOfThisWeek = DateTime.Today.AddDays(-diff);
            DateTime start = weekFilter == 1 ? startOfThisWeek : startOfThisWeek.AddDays(-7);
            DateTime end = weekFilter == 1 ? startOfThisWeek.AddDays(7) : startOfThisWeek;
            filteredDecks = filteredDecks.Where(d => d.CreatedAt >= start && d.CreatedAt < end);
        }

        foreach (var deck in filteredDecks.OrderByDescending(d => d.CreatedAt))
        {
            var deckItems = _db.Items.Where(i => i.DeckId == deck.Id).ToList();
            int mastered = deckItems.Count(i => i.Status == MasteryStatus.Mastered);
            int forgotten = deckItems.Count(i => i.IsForgotten);
            int due = deckItems.Count(i => i.IsMemorizedDue(now));
            bool isSelected = deck.Id == _selectedDeckId;

            var card = new Border
            {
                Background = (Brush)FindResource(isSelected ? "AccentSoftBg" : "BgCard"),
                BorderBrush = isSelected
                    ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x55, 0xE1, 0x1D, 0x48))
                    : (Brush)FindResource("BorderDivider"),
                BorderThickness = new Thickness(0.75),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16),
                Margin = new Thickness(0, 0, 0, 12),
                Effect = (System.Windows.Media.Effects.Effect)FindResource("CardShadow"),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            card.MouseLeftButtonUp += (_, _) =>
            {
                _selectedDeckId = deck.Id;
                RenderDecksList();
                RenderItemsList();
            };

            var stack = new StackPanel();
            var headerRow = new Grid();
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleStack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock
            {
                Text = deck.Title,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("TextPrimary"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });
            var catPill = new Border
            {
                Background = (Brush)FindResource("BgGhost"),
                BorderBrush = (Brush)FindResource("BorderDivider"),
                BorderThickness = new Thickness(0.75),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = deck.Category.ToDisplayName(),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("TextSecondary")
                }
            };
            titleStack.Children.Add(catPill);
            Grid.SetColumn(titleStack, 0);
            headerRow.Children.Add(titleStack);

            var countBlock = new TextBlock
            {
                Text = $"{deckItems.Count} thẻ · {mastered} thuộc",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("AccentSoftFg"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            Grid.SetColumn(countBlock, 1);
            headerRow.Children.Add(countBlock);
            stack.Children.Add(headerRow);

            string sub = $"🔴 {forgotten} chưa nhớ  ·  🟡 {due} đến hạn  ·  {deck.CreatedAt:dd/MM/yyyy}";
            if (deck.BestMatchSeconds is double best)
                sub += $"  ·  🏆 Ghép thẻ: {best:F1}s";

            stack.Children.Add(new TextBlock
            {
                Text = sub,
                FontSize = 11.5,
                Foreground = (Brush)FindResource("TextSecondary"),
                Margin = new Thickness(0, 4, 0, 2)
            });

            DateTime? lastReviewed = deckItems.Count > 0 ? deckItems.Max(i => i.LastReviewedAt) : null;
            string lastReviewText = lastReviewed is DateTime lr
                ? $"🕒 Lần ôn gần nhất: {lr:dd/MM/yyyy HH:mm}"
                : "🕒 Lần ôn gần nhất: Chưa ôn lần nào";
            stack.Children.Add(new TextBlock
            {
                Text = lastReviewText,
                FontSize = 11,
                Foreground = (Brush)FindResource("TextMuted"),
                Margin = new Thickness(0, 0, 0, 8)
            });

            // Mastery Progress Bar (clean 1px hairline when 0%, 4px progress bar when > 0%)
            double ratio = deckItems.Count == 0 ? 0 : (double)mastered / deckItems.Count;
            if (ratio <= 0)
            {
                stack.Children.Add(new Border
                {
                    Height = 0.75,
                    Background = (Brush)FindResource("BorderDivider"),
                    Margin = new Thickness(0, 2, 0, 10)
                });
            }
            else
            {
                var progressBg = new Border
                {
                    Height = 4,
                    CornerRadius = new CornerRadius(2),
                    Background = (Brush)FindResource("BorderDivider"),
                    Margin = new Thickness(0, 0, 0, 10),
                    Child = new Border
                    {
                        Height = 4,
                        CornerRadius = new CornerRadius(2),
                        Background = (Brush)FindResource("AccentPrimary"),
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                        Width = Math.Max(0, 320 * ratio)
                    }
                };
                stack.Children.Add(progressBg);
            }

            var actions = new WrapPanel();
            actions.Children.Add(CreateDeckActionBtn("🃏 Flashcard", () => StartDeckStudy(deck, StudyMode.Flashcard)));
            actions.Children.Add(CreateDeckActionBtn("🔘 Trắc nghiệm", () => StartDeckStudy(deck, StudyMode.MultipleChoice)));
            actions.Children.Add(CreateDeckActionBtn("🎧 Nghe", () => StartDeckStudy(deck, StudyMode.Listening)));
            actions.Children.Add(CreateDeckActionBtn("✍ Điền từ", () => StartDeckStudy(deck, StudyMode.Written)));
            actions.Children.Add(CreateDeckActionBtn("⚡ Kết hợp", () => StartDeckStudy(deck, StudyMode.Combined)));
            actions.Children.Add(CreateDeckActionBtn("🎮 Ghép thẻ", () => StartDeckStudy(deck, StudyMode.Match)));
            actions.Children.Add(CreateDeckActionBtn("👁 Xem chi tiết", () => ShowDeckDetail(deck)));
            actions.Children.Add(CreateDeckActionBtn("🔀 Gộp", () => MergeDeck(deck)));
            actions.Children.Add(CreateDeckActionBtn("✏ Sửa", () => EditDeck(deck)));
            actions.Children.Add(CreateDeckActionBtn("🗑", () => DeleteDeck(deck)));

            stack.Children.Add(actions);
            card.Child = stack;
            DecksListPanel.Children.Add(card);
        }
    }

    private Button CreateDeckActionBtn(string label, Action onClick)
    {
        var btn = new Button
        {
            Content = label,
            Style = (Style)FindResource("MiniActionButtonStyle"),
            Background = (Brush)FindResource("BgCard"),
            BorderThickness = new Thickness(0),
            Margin = new Thickness(0, 0, 6, 4)
        };
        btn.Click += (_, e) =>
        {
            e.Handled = true;
            onClick();
        };
        return btn;
    }

    private void RenderItemsList()
    {
        ItemsListPanel.Children.Clear();
        var now = DateTime.Now;
        string query = SearchBox.Text;

        IEnumerable<StudyItem> source = string.IsNullOrWhiteSpace(query) && _activeFilter == "All" && _selectedDeckId != null
            ? _db.Items.Where(i => i.DeckId == _selectedDeckId)
            : _db.Items;

        source = _activeFilter switch
        {
            "Forgotten" => source.Where(i => i.IsForgotten),
            "Due" => source.Where(i => i.IsDueForReview(now)),
            "New" => source.Where(i => i.Status == MasteryStatus.New),
            "Mastered" => source.Where(i => i.Status == MasteryStatus.Mastered),
            _ => source
        };

        if (!string.IsNullOrWhiteSpace(query))
        {
            source = source.Where(i => VietnameseSearchHelper.MatchesQuery(query, i.Term, i.Reading, i.Meaning, i.Note));
        }

        var list = source.ToList();
        var activeDeck = _db.Decks.FirstOrDefault(d => d.Id == _selectedDeckId);
        ItemsPanelTitle.Text = !string.IsNullOrWhiteSpace(query) || _activeFilter != "All"
            ? $"Kết quả lọc ({list.Count} thẻ)"
            : $"{activeDeck?.Title ?? "Thẻ từ vựng"} ({list.Count})";

        foreach (var item in list)
        {
            var row = new Border
            {
                Background = (Brush)FindResource("BgSubCard"),
                BorderBrush = (Brush)FindResource("BorderDivider"),
                BorderThickness = new Thickness(0.75),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 7)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var info = new StackPanel();
            string topLine = string.IsNullOrWhiteSpace(item.Reading) || item.Reading == item.Term
                ? item.Term
                : $"{item.Term}  ({item.Reading})";
            info.Children.Add(new TextBlock
            {
                Text = topLine,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Yu Gothic UI, Segoe UI"),
                Foreground = (Brush)FindResource("TextPrimary")
            });
            info.Children.Add(new TextBlock
            {
                Text = item.Meaning,
                FontSize = 12,
                Foreground = (Brush)FindResource("TextSecondary"),
                TextWrapping = TextWrapping.Wrap
            });
            if (!string.IsNullOrWhiteSpace(item.Note))
            {
                info.Children.Add(new TextBlock
                {
                    Text = $"💡 {item.Note}",
                    FontSize = 11,
                    Foreground = (Brush)FindResource("TextMuted"),
                    TextWrapping = TextWrapping.Wrap
                });
            }
            Grid.SetColumn(info, 0);
            grid.Children.Add(info);

            var right = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(CreateStatusBadge(item, now));

            var speakBtn = new Button { Content = "🔊", Style = (Style)FindResource("MiniActionButtonStyle"), Margin = new Thickness(6, 0, 4, 0), ToolTip = "Phát âm" };
            speakBtn.Click += (_, _) => JapaneseTtsService.SpeakAsync(string.IsNullOrWhiteSpace(item.Reading) ? item.Term : item.Reading);
            right.Children.Add(speakBtn);

            var dictBtn = new Button { Content = "📖", Style = (Style)FindResource("MiniActionButtonStyle"), Margin = new Thickness(0, 0, 4, 0), ToolTip = "Tra từ điển Nhật - Việt" };
            dictBtn.Click += (_, _) => LookupTermInDictionary(item.Term);
            right.Children.Add(dictBtn);

            var moveBtn = new Button { Content = "📦", Style = (Style)FindResource("MiniActionButtonStyle"), Margin = new Thickness(0, 0, 4, 0), ToolTip = "Chuyển / Sao chép sang bộ khác" };
            moveBtn.Click += (_, _) => MoveOrCopyItem(item);
            right.Children.Add(moveBtn);

            var editBtn = new Button { Content = "✏", Style = (Style)FindResource("MiniActionButtonStyle"), Margin = new Thickness(0, 0, 4, 0), ToolTip = "Sửa thẻ" };
            editBtn.Click += (_, _) => EditItem(item);
            right.Children.Add(editBtn);

            if (GeminiParserService.ExtractUniqueKanji(item.Term).Count > 0)
            {
                var kanjiBtn = new Button { Content = "漢", Style = (Style)FindResource("MiniActionButtonStyle"), Margin = new Thickness(0, 0, 4, 0), ToolTip = "Phân tích Kanji (bộ thủ, âm On/Kun, mẹo nhớ, từ ghép)" };
                kanjiBtn.Click += (_, _) => OpenKanjiAnalysis(item.Term);
                right.Children.Add(kanjiBtn);
            }

            var delBtn = new Button { Content = "✕", Style = (Style)FindResource("MiniActionButtonStyle"), ToolTip = "Xóa thẻ" };
            delBtn.Click += (_, _) => DeleteItem(item);
            right.Children.Add(delBtn);

            var ctx = new ContextMenu();
            var mDict = new MenuItem { Header = "📖 Tra từ điển Nhật - Việt" };
            mDict.Click += (_, _) => LookupTermInDictionary(item.Term);
            ctx.Items.Add(mDict);
            if (GeminiParserService.ExtractUniqueKanji(item.Term).Count > 0)
            {
                var mKanji = new MenuItem { Header = "🔍 Phân tích Kanji (Bộ thủ & Mẹo nhớ)" };
                mKanji.Click += (_, _) => OpenKanjiAnalysis(item.Term);
                ctx.Items.Add(mKanji);
            }
            var mMove = new MenuItem { Header = "📦 Chuyển / Sao chép sang bộ khác" };
            mMove.Click += (_, _) => MoveOrCopyItem(item);
            var mEdit = new MenuItem { Header = "✏ Sửa thẻ" };
            mEdit.Click += (_, _) => EditItem(item);
            var mDel = new MenuItem { Header = "🗑 Xóa thẻ" };
            mDel.Click += (_, _) => DeleteItem(item);
            ctx.Items.Add(mMove);
            ctx.Items.Add(mEdit);
            ctx.Items.Add(mDel);
            row.ContextMenu = ctx;

            Grid.SetColumn(right, 1);
            grid.Children.Add(right);

            row.Child = grid;
            ItemsListPanel.Children.Add(row);
        }
    }

    private Border CreateStatusBadge(StudyItem item, DateTime now)
    {
        (string text, string bgKey, string fgKey) = item.Status switch
        {
            MasteryStatus.Forgotten => ("Chưa nhớ", "DangerBg", "DangerFg"),
            MasteryStatus.Mastered => item.IsMemorizedDue(now) ? ("Đến hạn ôn", "WarningBg", "WarningFg") : ("Đã thuộc", "AccentSoftBg", "AccentSoftFg"),
            MasteryStatus.Learning => item.IsMemorizedDue(now) ? ("Đến hạn ôn", "WarningBg", "WarningFg") : ($"Ôn sau {item.IntervalDays}n", "InfoBg", "InfoFg"),
            _ => ("Mới", "BgGhost", "TextMuted")
        };

        return new Border
        {
            Background = (Brush)FindResource(bgKey),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(9, 4, 9, 4),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Child = new TextBlock
            {
                Text = text,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource(fgKey),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            }
        };
    }

    private void StartDeckStudy(StudyDeck deck, StudyMode mode)
    {
        var items = _db.Items.Where(i => i.DeckId == deck.Id).ToList();
        if (items.Count == 0)
        {
            ShowToast("Bộ từ này chưa có thẻ nào.", false);
            return;
        }
        SwitchTab("Arena");
        ArenaView.StartSession(deck.Title, deck, items, mode);
    }

    private void OpenKanjiAnalysis(string text)
    {
        KanjiAnalysisWindow.OpenForText(this, _store, _settings, text, usage =>
        {
            if (usage != null)
                HandleAiUsageRecorded(usage);
        });
    }

    private void RefreshPomodoroUi()
    {
        _settings.EnsurePomodoroDate();
        int mins = _pomodoroRemainingSeconds / 60;
        int secs = _pomodoroRemainingSeconds % 60;
        string clock = $"{mins:00}:{secs:00}";

        PomodoroClockLargeText.Text = clock;
        PomodoroModeBadgeText.Text = _pomodoroMode switch
        {
            "short" => "Nghỉ ngắn",
            "long" => "Nghỉ dài",
            _ => "Tập trung"
        };
        PomodoroStartBtn.Content = _pomodoroRunning ? "⏸ Tạm dừng" : "▶ Bắt đầu";
        PomodoroPillPlayBtn.Content = _pomodoroRunning ? "⏸" : "▶";

        if (PomodoroPillToggleBtn.Template.FindName("PomodoroPillTimeText", PomodoroPillToggleBtn) is TextBlock pillTime)
            pillTime.Text = clock;
        if (PomodoroPillToggleBtn.Template.FindName("PomodoroPillCountText", PomodoroPillToggleBtn) is TextBlock pillCount)
            pillCount.Text = $" · {_settings.PomodoroSessionsToday}/{Math.Max(1, _settings.DailyPomodoroGoal)}";

        int pGoal = Math.Max(1, _settings.DailyPomodoroGoal);
        int rGoal = Math.Max(1, _settings.DailyReviewGoal);
        int reviewsToday = _db.ReviewsTodayDate?.Date == DateTime.Today ? _db.TotalReviewsToday : 0;

        PomodoroGoalText.Text = $"{_settings.PomodoroSessionsToday} / {pGoal}";
        PomodoroGoalBar.Maximum = pGoal;
        PomodoroGoalBar.Value = Math.Min(pGoal, _settings.PomodoroSessionsToday);

        ReviewGoalText.Text = $"{reviewsToday} / {rGoal}";
        ReviewGoalBar.Maximum = rGoal;
        ReviewGoalBar.Value = Math.Min(rGoal, reviewsToday);

        if (!PomodoroPopup.IsOpen)
        {
            PomodoroGoalInputBox.Text = pGoal.ToString();
            ReviewGoalInputBox.Text = rGoal.ToString();
        }
    }

    private void OnPomodoroTick(object? sender, EventArgs e)
    {
        if (_pomodoroRemainingSeconds > 0)
        {
            _pomodoroRemainingSeconds--;
            RefreshPomodoroUi();
            return;
        }

        _pomodoroTimer.Stop();
        _pomodoroRunning = false;
        try { System.Media.SystemSounds.Asterisk.Play(); } catch { }

        if (_pomodoroMode == "focus")
        {
            _settings.RecordPomodoroSession();
            _store.SaveSettings(_settings);
            bool isLong = _settings.PomodoroSessionsToday % 4 == 0;
            _pomodoroMode = isLong ? "long" : "short";
            _pomodoroRemainingSeconds = (isLong ? _settings.PomodoroLongBreakMinutes : _settings.PomodoroShortBreakMinutes) * 60;
            ShowToast(
                isLong
                    ? $"🎉 Tuyệt vời! Đã hoàn thành {_settings.PomodoroSessionsToday} phiên Pomodoro. Nghỉ dài {_settings.PomodoroLongBreakMinutes} phút nhé!"
                    : $"🎉 Hoàn thành 1 phiên Pomodoro ({_settings.PomodoroSessionsToday}/{_settings.DailyPomodoroGoal})! Nghỉ ngắn {_settings.PomodoroShortBreakMinutes} phút nhé.",
                true);
        }
        else
        {
            _pomodoroMode = "focus";
            _pomodoroRemainingSeconds = _settings.PomodoroFocusMinutes * 60;
            ShowToast("⏰ Hết giờ nghỉ! Sẵn sàng cho phiên tập trung tiếp theo.", true);
        }
        RefreshPomodoroUi();
    }

    private void OnTogglePomodoroPopupClick(object sender, RoutedEventArgs e)
    {
        PomodoroPopup.IsOpen = !PomodoroPopup.IsOpen;
        if (PomodoroPopup.IsOpen)
        {
            PomodoroGoalInputBox.Text = Math.Max(1, _settings.DailyPomodoroGoal).ToString();
            ReviewGoalInputBox.Text = Math.Max(1, _settings.DailyReviewGoal).ToString();
        }
        RefreshPomodoroUi();
    }

    private void OnPomodoroStartPauseClick(object sender, RoutedEventArgs e)
    {
        _pomodoroRunning = !_pomodoroRunning;
        if (_pomodoroRunning)
            _pomodoroTimer.Start();
        else
            _pomodoroTimer.Stop();
        RefreshPomodoroUi();
    }

    private void OnPomodoroResetClick(object sender, RoutedEventArgs e)
    {
        _pomodoroTimer.Stop();
        _pomodoroRunning = false;
        _pomodoroRemainingSeconds = _pomodoroMode switch
        {
            "short" => _settings.PomodoroShortBreakMinutes * 60,
            "long" => _settings.PomodoroLongBreakMinutes * 60,
            _ => _settings.PomodoroFocusMinutes * 60
        };
        RefreshPomodoroUi();
    }

    private void OnPomodoroPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string raw) return;
        string[] parts = raw.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[1], out int mins)) return;

        _pomodoroTimer.Stop();
        _pomodoroRunning = false;
        _pomodoroMode = parts[0];
        _pomodoroRemainingSeconds = Math.Clamp(mins, 1, 180) * 60;
        if (_pomodoroMode == "focus") _settings.PomodoroFocusMinutes = Math.Clamp(mins, 1, 180);
        else if (_pomodoroMode == "short") _settings.PomodoroShortBreakMinutes = Math.Clamp(mins, 1, 60);
        else _settings.PomodoroLongBreakMinutes = Math.Clamp(mins, 1, 60);
        _store.SaveSettings(_settings);
        RefreshPomodoroUi();
    }

    private void OnSavePomodoroGoalsClick(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(PomodoroGoalInputBox.Text.Trim(), out int pGoal))
            _settings.DailyPomodoroGoal = Math.Clamp(pGoal, 1, 24);
        if (int.TryParse(ReviewGoalInputBox.Text.Trim(), out int rGoal))
            _settings.DailyReviewGoal = Math.Clamp(rGoal, 5, 500);
        _store.SaveSettings(_settings);
        RefreshPomodoroUi();
        ShowToast($"✅ Đã lưu mục tiêu ngày: {_settings.DailyPomodoroGoal} Pomodoro · {_settings.DailyReviewGoal} lượt ôn.", true);
    }

    private void HandleAiUsageRecorded(AiTokenUsage usage)
    {
        _settings.RecordAiUsage(usage);
        _store.SaveSettings(_settings);
        RefreshAiUsageCard();
    }

    private void RefreshAiUsageCard()
    {
        _settings.EnsureAiUsageDate();
        const double dailySoftBudget = 250000d;
        AiUsageRequestsText.Text = $"{_settings.AiRequestsToday} lượt";
        AiUsageTokensText.Text = _settings.AiTotalTokensToday > 0
            ? $"Hôm nay: {FormatTokenCount(_settings.AiTotalTokensToday)} (Gửi {FormatTokenCount(_settings.AiPromptTokensToday)} · Trả về {FormatTokenCount(_settings.AiOutputTokensToday)})"
            : "Hôm nay: 0 điểm AI";
        AiUsageProgressBar.Maximum = dailySoftBudget;
        AiUsageProgressBar.Value = Math.Min(dailySoftBudget, _settings.AiTotalTokensToday);
        double pct = Math.Min(100, _settings.AiTotalTokensToday * 100.0 / dailySoftBudget);
        AiUsageMetaText.Text = $"Tổng: {_settings.AiTotalRequestsAllTime} lượt · {FormatTokenCount(_settings.AiTotalTokensAllTime)} ({pct:0.#}%)";
    }

    private static string FormatTokenCount(long tokens) => tokens switch
    {
        >= 1_000_000 => $"{tokens / 1_000_000.0:0.##}M",
        >= 1_000 => $"{tokens / 1_000.0:0.#}K",
        _ => tokens.ToString()
    };

    private async void HandleDeckSaved(string? existingDeckId, string title, DeckCategory category, List<StudyItem> items)
    {
        var (uniqueItems, duplicateItems) = StudyItemDeduplicator.FilterDuplicates(items, _db.Items);
        if (uniqueItems.Count == 0)
        {
            ShowToast($"⚠ Tất cả {items.Count} từ đều đã có trong thư viện, không lưu trùng!", false);
            return;
        }

        await RunWithScreenProgressAsync("💾 Đang lưu bộ thẻ & đồng bộ...", async () =>
        {
            StudyDeck? deck = existingDeckId != null ? _db.Decks.FirstOrDefault(d => d.Id == existingDeckId) : null;
            bool isNew = deck == null;
            if (deck == null)
            {
                deck = new StudyDeck { Title = title, Category = category, CreatedAt = DateTime.Now };
                _db.Decks.Add(deck);
            }

            foreach (var item in uniqueItems)
            {
                item.DeckId = deck.Id;
                item.CreatedAt = DateTime.Now;
                _db.Items.Add(item);
            }
            await _store.SaveDatabaseAsync(_db);

            _selectedDeckId = deck.Id;
            RefreshDashboard();
            ImportView.SetExistingDecks(_db.Decks);
            SwitchTab("Library");
            string skippedNote = duplicateItems.Count > 0 ? $" (bỏ qua {duplicateItems.Count} từ trùng)" : "";
            ShowToast(isNew
                ? $"✅ Đã lưu bộ '{deck.Title}' với {uniqueItems.Count} thẻ{skippedNote}!"
                : $"✅ Đã thêm {uniqueItems.Count} thẻ vào bộ '{deck.Title}'{skippedNote}!", true);
        });
    }

    private async void HandleDictionaryWordSaved(StudyItem item, string? existingDeckId, string? newDeckTitle)
    {
        var (uniqueItems, _) = StudyItemDeduplicator.FilterDuplicates([item], _db.Items);
        if (uniqueItems.Count == 0)
        {
            ShowToast($"⚠ Từ \"{item.Term}\" đã có sẵn trong thư viện, không lưu trùng!", false);
            return;
        }

        await RunWithScreenProgressAsync($"💾 Đang lưu \"{item.Term}\"...", async () =>
        {
            StudyDeck? deck = existingDeckId != null ? _db.Decks.FirstOrDefault(d => d.Id == existingDeckId) : null;
            if (deck == null && !string.IsNullOrWhiteSpace(newDeckTitle))
            {
                deck = _db.Decks.FirstOrDefault(d => string.Equals(d.Title, newDeckTitle, StringComparison.OrdinalIgnoreCase));
                if (deck == null)
                {
                    deck = new StudyDeck { Title = newDeckTitle.Trim(), CreatedAt = DateTime.Now };
                    _db.Decks.Add(deck);
                }
            }
            if (deck == null)
            {
                var todayNote = _db.LessonNotes.FirstOrDefault(n => n.StudyDate.Date == DateTime.Today);
                string targetTitle = todayNote != null
                    ? $"Buổi học: {(string.IsNullOrWhiteSpace(todayNote.Title) ? DateTime.Today.ToString("dd/MM/yyyy") : todayNote.Title)}"
                    : "📖 Từ điển đã lưu";

                deck = _db.Decks.FirstOrDefault(d => string.Equals(d.Title, targetTitle, StringComparison.OrdinalIgnoreCase));
                if (deck == null)
                {
                    deck = new StudyDeck { Title = targetTitle, CreatedAt = DateTime.Now };
                    _db.Decks.Add(deck);
                }
            }

            var copy = new StudyItem
            {
                DeckId = deck.Id,
                Type = item.Type,
                Term = item.Term,
                Reading = item.Reading,
                Meaning = item.Meaning,
                ExampleJp = item.ExampleJp,
                ExampleVi = item.ExampleVi,
                Note = item.Note,
                CreatedAt = DateTime.Now
            };
            _db.Items.Add(copy);
            await _store.SaveDatabaseAsync(_db);
            _selectedDeckId = deck.Id;
            RefreshDashboard();
            ImportView.SetExistingDecks(_db.Decks);
            ShowToast($"💾 Đã lưu '{copy.Term}' vào '{deck.Title}'!", true);
        });
    }

    private void HandleItemReviewed(StudyItem item, ReviewRating rating)
    {
        var now = DateTime.Now;
        SpacedRepetitionEngine.ApplyReview(item, rating, now);
        SpacedRepetitionEngine.RecordStudyActivity(_db, now, rating != ReviewRating.Again);

        // Lightweight O(1) sidebar update so clicking an answer is instant (<1ms)
        int reviewsToday = _db.ReviewsTodayDate?.Date == now.Date ? _db.TotalReviewsToday : 0;
        HeaderStreakText.Text = $"{_db.DailyStreak} ngày";
        SidebarTodayText.Text = $"Hôm nay: {reviewsToday} lượt ôn";
        _dashboardDirty = true;
        _hasPendingSave = true;

        // Defer Pomodoro UI refresh to low-priority background pass
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, RefreshPomodoroUi);

        // Debounced background save (2s idle) so rapid answering never triggers mid-session disk/Mongo GC hitch
        _cloudSaveCts?.Cancel();
        _cloudSaveCts = new CancellationTokenSource();
        var token = _cloudSaveCts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(2000, token);
                if (!token.IsCancellationRequested)
                {
                    _hasPendingSave = false;
                    _store.SaveDatabase(_db);
                }
            }
            catch (TaskCanceledException) { }
        }, token);
    }

    private void FlushPendingSave()
    {
        if (!_hasPendingSave) return;
        _cloudSaveCts?.Cancel();
        _hasPendingSave = false;
        _ = Task.Run(() => _store.SaveDatabase(_db));
    }

    private void HandleMatchBestTime(StudyDeck deck, double seconds)
    {
        deck.BestMatchSeconds = seconds;
        _dashboardDirty = true;
        _hasPendingSave = false;
        _cloudSaveCts?.Cancel();
        _ = Task.Run(() => _store.SaveDatabase(_db));
    }

    private async Task RunWithScreenProgressAsync(string message, Func<Task> work)
    {
        if (_isSavingAction) return;
        _isSavingAction = true;
        ActionLoadingText.Text = message;
        ActionLoadingOverlay.Visibility = Visibility.Visible;
        try
        {
            await work();
        }
        finally
        {
            ActionLoadingOverlay.Visibility = Visibility.Collapsed;
            _isSavingAction = false;
        }
    }

    private StackPanel CreateModalProgressSection(string message)
    {
        var box = new StackPanel
        {
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 14, 0, 0)
        };
        box.Children.Add(new TextBlock
        {
            Text = message,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("TextSecondary"),
            Margin = new Thickness(0, 0, 0, 6)
        });
        box.Children.Add(new System.Windows.Controls.ProgressBar
        {
            Style = (Style)FindResource("ModernProgressBarStyle"),
            IsIndeterminate = true,
            Height = 5
        });
        return box;
    }

    private async void DeleteDeck(StudyDeck deck)
    {
        int count = _db.Items.Count(i => i.DeckId == deck.Id);
        if (!Views.ConfirmDialog.Show(this, "Xác nhận xóa bộ từ",
                $"Bạn có chắc muốn xóa bộ \"{deck.Title}\" ({count} thẻ)? Hành động này không thể hoàn tác.",
                "Xóa bộ"))
            return;

        await RunWithScreenProgressAsync($"🗑 Đang xóa bộ \"{deck.Title}\"...", async () =>
        {
            _db.Decks.RemoveAll(d => d.Id == deck.Id);
            _db.Items.RemoveAll(i => i.DeckId == deck.Id);
            await _store.SaveDatabaseAsync(_db);
            if (_selectedDeckId == deck.Id)
                _selectedDeckId = _db.Decks.FirstOrDefault()?.Id;
            RefreshDashboard();
            ImportView.SetExistingDecks(_db.Decks);
            ShowToast($"Đã xóa bộ '{deck.Title}'.", true);
        });
    }

    private void OnCreateDeckClick(object sender, RoutedEventArgs e) => ShowDeckDialog(null);

    private void ShowDeckDetail(StudyDeck deck)
    {
        var dlg = new DeckDetailDialog(
            this,
            deck,
            () => _db.Items.Where(i => i.DeckId == deck.Id).ToList(),
            () => _settings,
            () =>
            {
                _selectedDeckId = deck.Id;
                ShowItemDialog(null);
            },
            item => EditItem(item),
            item => DeleteItem(item),
            HandleItemUpdated,
            HandleAiUsageRecorded,
            ShowToast);
        dlg.ShowDialog();
        RefreshDashboard();
    }

    private void EditDeck(StudyDeck deck) => ShowDeckDialog(deck);

    private void ShowDeckDialog(StudyDeck? existingDeck)
    {
        bool isNew = existingDeck == null;
        var dlg = new Window
        {
            Owner = this,
            Title = isNew ? "Tạo bộ thẻ mới" : "Sửa bộ thẻ",
            Width = 430,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = (Brush)FindResource("BgCard"),
            Foreground = (Brush)FindResource("TextPrimary")
        };
        var panel = new StackPanel { Margin = new Thickness(20) };

        panel.Children.Add(new TextBlock { Text = "Tên bộ thẻ", FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = (Brush)FindResource("TextSecondary") });
        var titleBox = new System.Windows.Controls.TextBox
        {
            Text = existingDeck?.Title ?? $"Bộ thẻ {DateTime.Now:dd/MM/yyyy}",
            Style = (Style)FindResource("ModernTextBoxStyle"),
            Height = 36,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 12)
        };
        panel.Children.Add(titleBox);

        panel.Children.Add(new TextBlock { Text = "Loại bộ thẻ", FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = (Brush)FindResource("TextSecondary") });
        var catCombo = new System.Windows.Controls.ComboBox
        {
            Style = (Style)FindResource("ModernComboBoxStyle"),
            Height = 36,
            Margin = new Thickness(0, 6, 0, 12)
        };
        foreach (DeckCategory cat in Enum.GetValues<DeckCategory>())
            catCombo.Items.Add(cat.ToDisplayName());
        catCombo.SelectedIndex = (int)(existingDeck?.Category ?? DeckCategory.Vocabulary);
        panel.Children.Add(catCombo);

        panel.Children.Add(new TextBlock { Text = "Mô tả", FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = (Brush)FindResource("TextSecondary") });
        var descBox = new System.Windows.Controls.TextBox
        {
            Text = existingDeck?.Description ?? string.Empty,
            Style = (Style)FindResource("ModernTextBoxStyle"),
            Height = 68,
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            Margin = new Thickness(0, 6, 0, 16)
        };
        panel.Children.Add(descBox);

        var btns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var cancel = new Button { Content = "Hủy", Style = (Style)FindResource("GhostButtonStyle"), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => dlg.Close();
        var save = new Button { Content = isNew ? "Tạo bộ thẻ" : "Lưu thay đổi", Style = (Style)FindResource("PrimaryButtonStyle") };
        var savingBox = CreateModalProgressSection(isNew ? "⏳ Đang tạo & đồng bộ bộ thẻ..." : "⏳ Đang lưu thay đổi & đồng bộ...");

        bool isSaving = false;
        dlg.Closing += (_, args) =>
        {
            if (isSaving) args.Cancel = true;
        };

        save.Click += async (_, _) =>
        {
            if (isSaving || string.IsNullOrWhiteSpace(titleBox.Text)) return;
            isSaving = true;
            save.IsEnabled = false;
            cancel.IsEnabled = false;
            titleBox.IsEnabled = false;
            catCombo.IsEnabled = false;
            descBox.IsEnabled = false;
            savingBox.Visibility = Visibility.Visible;

            try
            {
                var chosenCategory = catCombo.SelectedIndex is >= 0 and <= 3
                    ? (DeckCategory)catCombo.SelectedIndex
                    : DeckCategory.Vocabulary;

                if (existingDeck == null)
                {
                    var fresh = new StudyDeck
                    {
                        Title = titleBox.Text.Trim(),
                        Description = descBox.Text.Trim(),
                        Category = chosenCategory,
                        CreatedAt = DateTime.Now
                    };
                    _db.Decks.Add(fresh);
                    _selectedDeckId = fresh.Id;
                }
                else
                {
                    existingDeck.Title = titleBox.Text.Trim();
                    existingDeck.Description = descBox.Text.Trim();
                    existingDeck.Category = chosenCategory;
                }

                await _store.SaveDatabaseAsync(_db);
                RefreshDashboard();
                ImportView.SetExistingDecks(_db.Decks);
                ShowToast(isNew ? "✅ Đã tạo bộ thẻ mới!" : "✅ Đã cập nhật bộ thẻ!", true);
                isSaving = false;
                dlg.Close();
            }
            catch (Exception ex)
            {
                isSaving = false;
                savingBox.Visibility = Visibility.Collapsed;
                save.IsEnabled = true;
                cancel.IsEnabled = true;
                titleBox.IsEnabled = true;
                catCombo.IsEnabled = true;
                descBox.IsEnabled = true;
                ShowToast($"Lỗi lưu bộ thẻ: {ex.Message}", false);
            }
        };
        btns.Children.Add(cancel);
        btns.Children.Add(save);
        panel.Children.Add(btns);
        panel.Children.Add(savingBox);
        dlg.Content = panel;
        dlg.ShowDialog();
    }

    private void OnCreateItemClick(object sender, RoutedEventArgs e)
    {
        if (_db.Decks.Count == 0)
        {
            ShowToast("Hãy tạo ít nhất 1 bộ thẻ trước khi thêm thẻ.", false);
            return;
        }
        if (_selectedDeckId == null || _db.Decks.All(d => d.Id != _selectedDeckId))
            _selectedDeckId = _db.Decks[0].Id;

        ShowItemDialog(null);
    }

    private void HandleItemUpdated(StudyItem item)
    {
        _ = _store.SaveDatabaseAsync(_db);
        RefreshDashboard();
    }

    private void EditItem(StudyItem item) => ShowItemDialog(item);

    private void ShowItemDialog(StudyItem? existingItem)
    {
        bool isNew = existingItem == null;
        var dlg = new Window
        {
            Owner = this,
            Title = isNew ? "Thêm thẻ học mới" : "Sửa thẻ học",
            Width = 460,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = (Brush)FindResource("BgCard"),
            Foreground = (Brush)FindResource("TextPrimary")
        };
        var panel = new StackPanel { Margin = new Thickness(20) };

        panel.Children.Add(new TextBlock { Text = "Loại thẻ", FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = (Brush)FindResource("TextSecondary") });
        var typeCombo = new System.Windows.Controls.ComboBox
        {
            Style = (Style)FindResource("ModernComboBoxStyle"),
            Height = 36,
            Margin = new Thickness(0, 5, 0, 10)
        };
        typeCombo.Items.Add("Từ vựng");
        typeCombo.Items.Add("Ngữ pháp");
        typeCombo.Items.Add("Ghi chú");
        typeCombo.SelectedIndex = (int)(existingItem?.Type ?? StudyItemType.Vocabulary);
        panel.Children.Add(typeCombo);

        System.Windows.Controls.TextBox AddField(string label, string value, int height = 36)
        {
            panel.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = (Brush)FindResource("TextSecondary") });
            var tb = new System.Windows.Controls.TextBox { Text = value, Style = (Style)FindResource("ModernTextBoxStyle"), Height = height, VerticalContentAlignment = height > 40 ? VerticalAlignment.Top : VerticalAlignment.Center, TextWrapping = height > 40 ? TextWrapping.Wrap : TextWrapping.NoWrap, Margin = new Thickness(0, 5, 0, 10) };
            panel.Children.Add(tb);
            return tb;
        }
        var termBox = AddField("Từ / Mẫu câu (JP)", existingItem?.Term ?? string.Empty);
        var readingBox = AddField("Cách đọc (Kana)", existingItem?.Reading ?? string.Empty);
        var meaningBox = AddField("Nghĩa tiếng Việt", existingItem?.Meaning ?? string.Empty);
        var exJpBox = AddField("Ví dụ (JP)", existingItem?.ExampleJp ?? string.Empty);
        var exViBox = AddField("Ví dụ (VI)", existingItem?.ExampleVi ?? string.Empty);
        var noteBox = AddField("Ghi chú", existingItem?.Note ?? string.Empty, 56);

        // Image URL + AI Web Image Picker
        panel.Children.Add(new TextBlock { Text = "Hình minh hoạ (URL / ảnh máy tính)", FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = (Brush)FindResource("TextSecondary") });
        var imgRow = new Grid { Margin = new Thickness(0, 5, 0, 10) };
        imgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        imgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var imageUrlBox = new System.Windows.Controls.TextBox
        {
            Text = existingItem?.ImageUrl ?? string.Empty,
            Style = (Style)FindResource("ModernTextBoxStyle"),
            Height = 36,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        Grid.SetColumn(imageUrlBox, 0);
        imgRow.Children.Add(imageUrlBox);
        var pickImgBtn = new Button
        {
            Content = "✨ Tìm ảnh AI",
            Style = (Style)FindResource("MiniActionButtonStyle"),
            Height = 36,
            Padding = new Thickness(11, 0, 11, 0)
        };
        pickImgBtn.Click += (_, _) =>
        {
            var tempItem = existingItem != null
                ? new StudyItem { Id = existingItem.Id, Term = termBox.Text.Trim(), Reading = readingBox.Text.Trim(), Meaning = meaningBox.Text.Trim(), ImageUrl = imageUrlBox.Text.Trim() }
                : new StudyItem { Term = termBox.Text.Trim(), Reading = readingBox.Text.Trim(), Meaning = meaningBox.Text.Trim(), ImageUrl = imageUrlBox.Text.Trim() };
            var picker = new WordImagePickerDialog(dlg, _settings, tempItem, HandleAiUsageRecorded);
            if (picker.ShowDialog() == true && picker.DidChange)
                imageUrlBox.Text = picker.SelectedImageUrl;
        };
        Grid.SetColumn(pickImgBtn, 1);
        imgRow.Children.Add(pickImgBtn);
        panel.Children.Add(imgRow);

        var btns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        var cancel = new Button { Content = "Hủy", Style = (Style)FindResource("GhostButtonStyle"), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => dlg.Close();
        var save = new Button { Content = isNew ? "Thêm thẻ" : "Lưu thẻ", Style = (Style)FindResource("PrimaryButtonStyle") };
        var savingBox = CreateModalProgressSection(isNew ? "⏳ Đang thêm thẻ & đồng bộ..." : "⏳ Đang lưu thẻ & đồng bộ...");

        bool isSaving = false;
        dlg.Closing += (_, args) =>
        {
            if (isSaving) args.Cancel = true;
        };

        save.Click += async (_, _) =>
        {
            if (isSaving) return;
            if (string.IsNullOrWhiteSpace(termBox.Text) && string.IsNullOrWhiteSpace(meaningBox.Text))
            {
                ShowToast("Vui lòng nhập ít nhất Từ hoặc Nghĩa tiếng Việt.", false);
                return;
            }

            isSaving = true;
            save.IsEnabled = false;
            cancel.IsEnabled = false;
            typeCombo.IsEnabled = false;
            termBox.IsEnabled = false;
            readingBox.IsEnabled = false;
            meaningBox.IsEnabled = false;
            exJpBox.IsEnabled = false;
            exViBox.IsEnabled = false;
            noteBox.IsEnabled = false;
            imageUrlBox.IsEnabled = false;
            pickImgBtn.IsEnabled = false;
            savingBox.Visibility = Visibility.Visible;

            try
            {
                var chosenType = typeCombo.SelectedIndex is >= 0 and <= 2
                    ? (StudyItemType)typeCombo.SelectedIndex
                    : StudyItemType.Vocabulary;

                if (existingItem == null)
                {
                    var fresh = new StudyItem
                    {
                        DeckId = _selectedDeckId ?? _db.Decks[0].Id,
                        Type = chosenType,
                        Term = termBox.Text.Trim(),
                        Reading = readingBox.Text.Trim(),
                        Meaning = meaningBox.Text.Trim(),
                        ExampleJp = exJpBox.Text.Trim(),
                        ExampleVi = exViBox.Text.Trim(),
                        Note = noteBox.Text.Trim(),
                        ImageUrl = imageUrlBox.Text.Trim(),
                        CreatedAt = DateTime.Now
                    };
                    _db.Items.Add(fresh);
                }
                else
                {
                    existingItem.Type = chosenType;
                    existingItem.Term = termBox.Text.Trim();
                    existingItem.Reading = readingBox.Text.Trim();
                    existingItem.Meaning = meaningBox.Text.Trim();
                    existingItem.ExampleJp = exJpBox.Text.Trim();
                    existingItem.ExampleVi = exViBox.Text.Trim();
                    existingItem.Note = noteBox.Text.Trim();
                    existingItem.ImageUrl = imageUrlBox.Text.Trim();
                }

                await _store.SaveDatabaseAsync(_db);
                RefreshDashboard();
                ShowToast(isNew ? "✅ Đã thêm thẻ mới!" : "Đã cập nhật thẻ!", true);
                isSaving = false;
                dlg.Close();
            }
            catch (Exception ex)
            {
                isSaving = false;
                savingBox.Visibility = Visibility.Collapsed;
                save.IsEnabled = true;
                cancel.IsEnabled = true;
                typeCombo.IsEnabled = true;
                termBox.IsEnabled = true;
                readingBox.IsEnabled = true;
                meaningBox.IsEnabled = true;
                exJpBox.IsEnabled = true;
                exViBox.IsEnabled = true;
                noteBox.IsEnabled = true;
                imageUrlBox.IsEnabled = true;
                pickImgBtn.IsEnabled = true;
                ShowToast($"Lỗi lưu thẻ: {ex.Message}", false);
            }
        };
        btns.Children.Add(cancel);
        btns.Children.Add(save);
        panel.Children.Add(btns);
        panel.Children.Add(savingBox);
        dlg.Content = panel;
        dlg.ShowDialog();
    }

    private void MoveOrCopyItem(StudyItem item)
    {
        var targets = _db.Decks.Where(d => d.Id != item.DeckId).OrderByDescending(d => d.CreatedAt).ToList();
        if (targets.Count == 0)
        {
            ShowToast("Cần ít nhất 2 bộ thẻ để chuyển hoặc sao chép.", false);
            return;
        }

        var dlg = new Window
        {
            Owner = this,
            Title = "Chuyển / Sao chép thẻ",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = (Brush)FindResource("BgCard"),
            Foreground = (Brush)FindResource("TextPrimary")
        };
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = $"Thẻ: {item.Term} — {item.Meaning}", FontWeight = FontWeights.Bold, FontSize = 13.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        panel.Children.Add(new TextBlock { Text = "Chọn bộ thẻ đích", FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = (Brush)FindResource("TextSecondary") });

        var deckCombo = new System.Windows.Controls.ComboBox
        {
            Style = (Style)FindResource("ModernComboBoxStyle"),
            Height = 36,
            Margin = new Thickness(0, 6, 0, 12)
        };
        foreach (var d in targets)
            deckCombo.Items.Add(new ComboBoxItem { Content = $"{d.Title} ({d.Category.ToDisplayName()})", Tag = d.Id });
        deckCombo.SelectedIndex = 0;
        panel.Children.Add(deckCombo);

        var copyCheck = new System.Windows.Controls.CheckBox
        {
            Content = "Giữ lại bản gốc ở bộ hiện tại (Sao chép thay vì Di chuyển)",
            IsChecked = false,
            Foreground = (Brush)FindResource("TextPrimary"),
            Margin = new Thickness(0, 0, 0, 16)
        };
        panel.Children.Add(copyCheck);

        var btns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var cancel = new Button { Content = "Hủy", Style = (Style)FindResource("GhostButtonStyle"), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => dlg.Close();
        var confirm = new Button { Content = "Thực hiện", Style = (Style)FindResource("PrimaryButtonStyle") };
        var savingBox = CreateModalProgressSection("⏳ Đang cập nhật & đồng bộ...");

        bool isSaving = false;
        dlg.Closing += (_, args) => { if (isSaving) args.Cancel = true; };
        confirm.Click += async (_, _) =>
        {
            if (isSaving || deckCombo.SelectedItem is not ComboBoxItem sel || sel.Tag is not string targetId) return;
            isSaving = true;
            confirm.IsEnabled = false;
            cancel.IsEnabled = false;
            deckCombo.IsEnabled = false;
            copyCheck.IsEnabled = false;
            savingBox.Visibility = Visibility.Visible;

            try
            {
                bool isCopy = copyCheck.IsChecked == true;
                if (isCopy)
                {
                    _db.Items.Add(new StudyItem
                    {
                        DeckId = targetId,
                        Type = item.Type,
                        Term = item.Term,
                        Reading = item.Reading,
                        Meaning = item.Meaning,
                        ExampleJp = item.ExampleJp,
                        ExampleVi = item.ExampleVi,
                        Note = item.Note,
                        CreatedAt = DateTime.Now
                    });
                }
                else
                {
                    item.DeckId = targetId;
                }

                await _store.SaveDatabaseAsync(_db);
                RefreshDashboard();
                ShowToast(isCopy ? "✅ Đã sao chép thẻ sang bộ mới!" : "✅ Đã di chuyển thẻ sang bộ mới!", true);
                isSaving = false;
                dlg.Close();
            }
            catch (Exception ex)
            {
                isSaving = false;
                savingBox.Visibility = Visibility.Collapsed;
                confirm.IsEnabled = true;
                cancel.IsEnabled = true;
                deckCombo.IsEnabled = true;
                copyCheck.IsEnabled = true;
                ShowToast($"Lỗi: {ex.Message}", false);
            }
        };
        btns.Children.Add(cancel);
        btns.Children.Add(confirm);
        panel.Children.Add(btns);
        panel.Children.Add(savingBox);
        dlg.Content = panel;
        dlg.ShowDialog();
    }

    private void MergeDeck(StudyDeck sourceDeck)
    {
        var targets = _db.Decks.Where(d => d.Id != sourceDeck.Id).OrderByDescending(d => d.CreatedAt).ToList();
        if (targets.Count == 0)
        {
            ShowToast("Cần ít nhất 2 bộ thẻ để gộp.", false);
            return;
        }

        int sourceCount = _db.Items.Count(i => i.DeckId == sourceDeck.Id);
        var dlg = new Window
        {
            Owner = this,
            Title = "Gộp bộ thẻ",
            Width = 430,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = (Brush)FindResource("BgCard"),
            Foreground = (Brush)FindResource("TextPrimary")
        };
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = $"Gộp {sourceCount} thẻ từ \"{sourceDeck.Title}\" vào bộ khác", FontWeight = FontWeights.Bold, FontSize = 13.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        panel.Children.Add(new TextBlock { Text = "Chọn bộ thẻ nhận", FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = (Brush)FindResource("TextSecondary") });

        var deckCombo = new System.Windows.Controls.ComboBox
        {
            Style = (Style)FindResource("ModernComboBoxStyle"),
            Height = 36,
            Margin = new Thickness(0, 6, 0, 12)
        };
        foreach (var d in targets)
            deckCombo.Items.Add(new ComboBoxItem { Content = $"{d.Title} ({d.Category.ToDisplayName()})", Tag = d.Id });
        deckCombo.SelectedIndex = 0;
        panel.Children.Add(deckCombo);

        var deleteSourceCheck = new System.Windows.Controls.CheckBox
        {
            Content = "Xóa bộ thẻ nguồn sau khi gộp xong",
            IsChecked = true,
            Foreground = (Brush)FindResource("TextPrimary"),
            Margin = new Thickness(0, 0, 0, 16)
        };
        panel.Children.Add(deleteSourceCheck);

        var btns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var cancel = new Button { Content = "Hủy", Style = (Style)FindResource("GhostButtonStyle"), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => dlg.Close();
        var confirm = new Button { Content = "Gộp bộ thẻ", Style = (Style)FindResource("PrimaryButtonStyle") };
        var savingBox = CreateModalProgressSection("⏳ Đang gộp bộ thẻ & đồng bộ...");

        bool isSaving = false;
        dlg.Closing += (_, args) => { if (isSaving) args.Cancel = true; };
        confirm.Click += async (_, _) =>
        {
            if (isSaving || deckCombo.SelectedItem is not ComboBoxItem sel || sel.Tag is not string targetId) return;
            isSaving = true;
            confirm.IsEnabled = false;
            cancel.IsEnabled = false;
            deckCombo.IsEnabled = false;
            deleteSourceCheck.IsEnabled = false;
            savingBox.Visibility = Visibility.Visible;

            try
            {
                var sourceItems = _db.Items.Where(i => i.DeckId == sourceDeck.Id).ToList();
                var targetExisting = _db.Items.Where(i => i.DeckId == targetId).ToList();
                var (uniqueToMove, _) = StudyItemDeduplicator.FilterDuplicates(sourceItems, targetExisting);

                bool removeSource = deleteSourceCheck.IsChecked == true;
                if (removeSource)
                {
                    foreach (var it in uniqueToMove)
                        it.DeckId = targetId;
                    _db.Items.RemoveAll(i => i.DeckId == sourceDeck.Id);
                    _db.Decks.RemoveAll(d => d.Id == sourceDeck.Id);
                }
                else
                {
                    foreach (var it in uniqueToMove)
                    {
                        _db.Items.Add(new StudyItem
                        {
                            DeckId = targetId,
                            Type = it.Type,
                            Term = it.Term,
                            Reading = it.Reading,
                            Meaning = it.Meaning,
                            ExampleJp = it.ExampleJp,
                            ExampleVi = it.ExampleVi,
                            Note = it.Note,
                            CreatedAt = DateTime.Now
                        });
                    }
                }

                _selectedDeckId = targetId;
                await _store.SaveDatabaseAsync(_db);
                RefreshDashboard();
                ShowToast($"✅ Đã gộp {uniqueToMove.Count} thẻ vào bộ đích!", true);
                isSaving = false;
                dlg.Close();
            }
            catch (Exception ex)
            {
                isSaving = false;
                savingBox.Visibility = Visibility.Collapsed;
                confirm.IsEnabled = true;
                cancel.IsEnabled = true;
                deckCombo.IsEnabled = true;
                deleteSourceCheck.IsEnabled = true;
                ShowToast($"Lỗi gộp bộ: {ex.Message}", false);
            }
        };
        btns.Children.Add(cancel);
        btns.Children.Add(confirm);
        panel.Children.Add(btns);
        panel.Children.Add(savingBox);
        dlg.Content = panel;
        dlg.ShowDialog();
    }

    private async void DeleteItem(StudyItem item)
    {
        if (!Views.ConfirmDialog.Show(this, "Xác nhận xóa thẻ",
                $"Bạn có chắc muốn xóa thẻ \"{item.Term}\" ({item.Meaning})?",
                "Xóa thẻ"))
            return;

        await RunWithScreenProgressAsync($"🗑 Đang xóa thẻ \"{item.Term}\"...", async () =>
        {
            _db.Items.RemoveAll(i => i.Id == item.Id);
            await _store.SaveDatabaseAsync(_db);
            RefreshDashboard();
            ShowToast("Đã xóa thẻ.", true);
        });
    }

    private async void HandleSaveLessonNote(LessonNote note)
    {
        string title = string.IsNullOrWhiteSpace(note.Title) ? "bài học" : note.Title;
        await RunWithScreenProgressAsync($"💾 Đang lưu ghi chép \"{title}\"...", async () =>
        {
            await UpsertLocalNoteAsync(note);

            if (_settings.GoogleCalendarAutoSync && GoogleCalendarService.IsConnected(_settings))
            {
                var res = await _gcal.UpsertLessonEventAsync(_settings, note);
                if (res.Success && !string.IsNullOrWhiteSpace(res.EventId))
                {
                    note.GoogleEventId = res.EventId;
                    await UpsertLocalNoteAsync(note);
                    _store.SaveSettings(_settings);
                    ShowToast($"✅ Đã lưu & đồng bộ Google Calendar (nhắc trước {_settings.GoogleReminderMinutes}p)!", true);
                    return;
                }
            }

            ShowToast("✅ Đã lưu ghi chép bài học!", true);
        });
    }

    private async void HandleCalendarNoteUpsert(LessonNote note)
    {
        string title = string.IsNullOrWhiteSpace(note.Title) ? "buổi học" : note.Title;
        await RunWithScreenProgressAsync($"📅 Đang lưu lịch \"{title}\"...", async () =>
        {
            await UpsertLocalNoteAsync(note);
            NotesView.LoadNotes(_db.LessonNotes);
        });
    }

    private async Task UpsertLocalNoteAsync(LessonNote note)
    {
        int idx = _db.LessonNotes.FindIndex(n => n.Id == note.Id);
        if (idx >= 0)
            _db.LessonNotes[idx] = note;
        else
            _db.LessonNotes.Add(note);

        await _store.SaveDatabaseAsync(_db);
        NavNotesCountText.Text = _db.LessonNotes.Count.ToString();
        CalendarView.LoadData(_db.LessonNotes, _settings);
    }

    private async void HandleDeleteLessonNote(LessonNote note)
    {
        string title = string.IsNullOrWhiteSpace(note.Title) ? "(Chưa đặt tên)" : note.Title;
        await RunWithScreenProgressAsync($"🗑 Đang xóa \"{title}\"...", async () =>
        {
            _db.LessonNotes.RemoveAll(n => n.Id == note.Id);
            await _store.SaveDatabaseAsync(_db);
            NavNotesCountText.Text = _db.LessonNotes.Count.ToString();
            NotesView.LoadNotes(_db.LessonNotes);
            CalendarView.LoadData(_db.LessonNotes, _settings);
            ShowToast($"Đã xóa \"{title}\".", true);
        });
    }

    private void SwitchTab(string tab)
    {
        if (tab == "Admin" && !IsAdminSession())
            tab = "Notes";

        if (tab is not ("Arena" or "SmartReview"))
        {
            ArenaView.PauseActiveSession();
            FlushPendingSave();
        }

        if (_dashboardDirty && tab is "Dashboard" or "Library")
        {
            _dashboardDirty = false;
            RefreshDashboard();
            DashboardView.LoadData(_db, _settings, _store.IsCloudConnected, _store.LastSyncMessage);
        }

        DashboardView.Visibility = tab == "Dashboard" ? Visibility.Visible : Visibility.Collapsed;
        LibraryView.Visibility = tab == "Library" ? Visibility.Visible : Visibility.Collapsed;
        ImportView.Visibility = tab == "Import" ? Visibility.Visible : Visibility.Collapsed;
        SolverView.Visibility = tab == "Solver" ? Visibility.Visible : Visibility.Collapsed;
        WritingView.Visibility = tab == "Writing" ? Visibility.Visible : Visibility.Collapsed;
        ArenaView.Visibility = (tab == "Arena" || tab == "SmartReview") ? Visibility.Visible : Visibility.Collapsed;
        DictionaryView.Visibility = tab == "Dictionary" ? Visibility.Visible : Visibility.Collapsed;
        NotesView.Visibility = tab == "Notes" ? Visibility.Visible : Visibility.Collapsed;
        CalendarView.Visibility = tab == "Calendar" ? Visibility.Visible : Visibility.Collapsed;
        PortabilityView.Visibility = tab == "Portability" ? Visibility.Visible : Visibility.Collapsed;
        GuideView.Visibility = tab == "Guide" ? Visibility.Visible : Visibility.Collapsed;
        SupportView.Visibility = tab == "Support" ? Visibility.Visible : Visibility.Collapsed;
        AdminView.Visibility = tab == "Admin" ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = tab == "Settings" ? Visibility.Visible : Visibility.Collapsed;

        UIElement activeView = tab switch
        {
            "Dashboard" => DashboardView,
            "Import" => ImportView,
            "Solver" => SolverView,
            "Writing" => WritingView,
            "Arena" or "SmartReview" => ArenaView,
            "Dictionary" => DictionaryView,
            "Notes" => NotesView,
            "Calendar" => CalendarView,
            "Portability" => PortabilityView,
            "Guide" => GuideView,
            "Support" => SupportView,
            "Admin" => AdminView,
            "Settings" => SettingsView,
            _ => LibraryView
        };
        UiAnimations.AnimateViewEntrance(activeView);

        Button[] navs = [NavDashboardBtn, NavLibraryBtn, NavSmartReviewBtn, NavWritingBtn, NavImportBtn, NavSolverBtn, NavArenaBtn, NavNotesBtn, NavCalendarBtn, NavPortabilityBtn, NavSettingsBtn, NavGuideBtn, NavSupportBtn, NavAdminBtn];
        foreach (var btn in navs)
        {
            string? tag = btn.Tag?.ToString();
            bool active = tag == tab || (tab == "Arena" && tag == "SmartReview");
            if (active)
            {
                btn.SetResourceReference(BackgroundProperty, "AccentSoftBg");
                btn.SetResourceReference(ForegroundProperty, "AccentSoftFg");
            }
            else
            {
                btn.ClearValue(BackgroundProperty);
                btn.ClearValue(ForegroundProperty);
            }
            btn.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
        }
    }

    private void UpdateFilterChips()
    {
        Button[] chips = [FilterAllBtn, FilterForgottenBtn, FilterDueBtn, FilterNewBtn, FilterMasteredBtn];
        foreach (var chip in chips)
        {
            bool active = chip.Tag?.ToString() == _activeFilter;
            chip.SetResourceReference(BorderBrushProperty, active ? "AccentPrimary" : "BorderSubtle");
            chip.SetResourceReference(BackgroundProperty, active ? "AccentSoftBg" : "BgGhost");
            chip.SetResourceReference(ForegroundProperty, active ? "AccentSoftFg" : "TextPrimary");
        }
    }

    private void OnToggleSidebarClick(object sender, RoutedEventArgs e)
    {
        _isSidebarCollapsed = !_isSidebarCollapsed;
        SidebarColumn.Width = new GridLength(_isSidebarCollapsed ? 70 : 244);
        SidebarHeaderPanel.Margin = _isSidebarCollapsed ? new Thickness(8, 0, 8, 18) : new Thickness(14, 0, 14, 18);
        NavItemsStack.Margin = _isSidebarCollapsed ? new Thickness(6, 0, 4, 6) : new Thickness(14, 0, 8, 6);

        var vis = _isSidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
        BrandTextPanel.Visibility = vis;
        SyncBadgeBorder.Visibility = vis;
        NavGroupStudyLabel.Visibility = vis;
        NavGroupSysLabel.Visibility = vis;
        StreakCardBorder.Visibility = vis;
        AiUsageCardBorder.Visibility = vis;

        NavNotesBadge.Visibility = vis;
        NavLibraryBadge.Visibility = vis;
        if (_isSidebarCollapsed)
            NavDueBadge.Visibility = Visibility.Collapsed;
        else
            RefreshDashboard();

        Button[] navBtns = [NavDashboardBtn, NavNotesBtn, NavLibraryBtn, NavSmartReviewBtn, NavWritingBtn, NavImportBtn, NavSolverBtn, NavArenaBtn, NavCalendarBtn, NavPortabilityBtn, NavSettingsBtn, NavGuideBtn, NavSupportBtn, NavAdminBtn];
        foreach (var btn in navBtns)
            btn.Padding = _isSidebarCollapsed ? new Thickness(0, 9, 0, 9) : new Thickness(12, 10, 12, 10);

        StackPanel[] navContents = [NavDashboardContent, NavNotesContent, NavLibraryContent, NavSmartContent, NavWritingContent, NavImportContent, NavSolverContent, NavArenaContent, NavCalendarContent, NavPortabilityContent, NavSettingsContent, NavGuideContent, NavSupportContent, NavAdminContent];
        foreach (var panel in navContents)
            panel.HorizontalAlignment = _isSidebarCollapsed ? System.Windows.HorizontalAlignment.Center : System.Windows.HorizontalAlignment.Left;

        TextBlock[] navIcons = [NavDashboardIcon, NavNotesIcon, NavLibraryIcon, NavSmartIcon, NavWritingIcon, NavImportIcon, NavSolverIcon, NavArenaIcon, NavCalendarIcon, NavPortabilityIcon, NavSettingsIcon, NavGuideIcon, NavSupportIcon, NavAdminIcon];
        foreach (var icon in navIcons)
        {
            icon.FontSize = _isSidebarCollapsed ? 16 : 14.5;
            icon.Width = _isSidebarCollapsed ? 24 : 22;
        }

        TextBlock[] navLabels = [NavDashboardLabel, NavNotesLabel, NavLibraryLabel, NavSmartLabel, NavWritingLabel, NavImportLabel, NavSolverLabel, NavArenaLabel, NavCalendarLabel, NavPortabilityLabel, NavSettingsLabel, NavGuideLabel, NavSupportLabel, NavAdminLabel];
        foreach (var lbl in navLabels)
            lbl.Visibility = vis;

        HamburgerBtn.HorizontalAlignment = _isSidebarCollapsed
            ? System.Windows.HorizontalAlignment.Center
            : System.Windows.HorizontalAlignment.Right;
    }

    private void OnNavClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
            SwitchTab(tag);
    }

    private void OnGoToImportClick(object sender, RoutedEventArgs e) => SwitchTab("Import");

    private void OnSmartReviewClick(object sender, RoutedEventArgs e) => OpenSmartReview();

    private void OnQuickWeakStudyClick(object sender, RoutedEventArgs e)
    {
        var weak = StudyAnalyticsService.SelectWeakItems(_db.Items, 15);
        StartWeakItemsSession(weak);
    }

    private void StartWeakItemsSession(List<StudyItem> weak)
    {
        if (weak.Count == 0)
        {
            ShowToast("Chưa có từ nào trong thư viện để ôn nhanh.", false);
            return;
        }
        SwitchTab("Arena");
        ArenaView.StartSession($"🎯 Ôn nhanh {weak.Count} từ yếu", null, weak, StudyMode.MultipleChoice, fromSmartReview: false);
    }

    private void LookupTermInDictionary(string term)
    {
        if (string.IsNullOrWhiteSpace(term)) return;
        SwitchTab("Dictionary");
        DictionaryView.LookupWord(term);
    }

    private async void OnSyncBadgeClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        await SyncNowAsync();
    }

    private async Task SyncNowAsync()
    {
        if (string.IsNullOrWhiteSpace(_settings.CurrentUsername))
        {
            ShowToast("🔒 Bạn đang ở chế độ Khách. Hãy đăng nhập trong Cài đặt để đồng bộ trực tuyến!", false);
            return;
        }

        await RunWithScreenProgressAsync("🔄 Đang đồng bộ dữ liệu trực tuyến...", async () =>
        {
            await _store.SaveDatabaseAsync(_db);
            RefreshDashboard();
            ShowToast(_store.LastSyncMessage, _store.IsCloudConnected);
        });
    }

    private async Task HandleImportRowsAsync(List<ImportedCardRow> rows, string? existingDeckId, string? newDeckTitle, DeckCategory category)
    {
        await RunWithScreenProgressAsync($"📥 Đang nhập {rows.Count} thẻ vào thư viện...", async () =>
        {
            int added = 0;
            int skipped = 0;

            if (!string.IsNullOrWhiteSpace(existingDeckId))
            {
                var target = _db.Decks.FirstOrDefault(d => d.Id == existingDeckId);
                if (target != null)
                {
                    var (unique, dups) = StudyItemDeduplicator.FilterDuplicates(rows.Select(r => r.Item), _db.Items);
                    foreach (var it in unique)
                    {
                        it.DeckId = target.Id;
                        it.CreatedAt = DateTime.Now;
                        _db.Items.Add(it);
                    }
                    added = unique.Count;
                    skipped = dups.Count;
                    _selectedDeckId = target.Id;
                }
            }
            else
            {
                foreach (var grp in rows.GroupBy(r => string.IsNullOrWhiteSpace(newDeckTitle) ? (r.DeckTitle ?? $"Nhập dữ liệu {DateTime.Now:dd/MM}") : newDeckTitle.Trim()))
                {
                    var deck = _db.Decks.FirstOrDefault(d => string.Equals(d.Title, grp.Key, StringComparison.OrdinalIgnoreCase));
                    if (deck == null)
                    {
                        var firstCat = grp.First().Category;
                        deck = new StudyDeck
                        {
                            Title = grp.Key,
                            Category = string.IsNullOrWhiteSpace(newDeckTitle) ? firstCat : category,
                            CreatedAt = DateTime.Now
                        };
                        _db.Decks.Add(deck);
                    }
                    var (unique, dups) = StudyItemDeduplicator.FilterDuplicates(grp.Select(g => g.Item), _db.Items);
                    foreach (var it in unique)
                    {
                        it.DeckId = deck.Id;
                        it.CreatedAt = DateTime.Now;
                        _db.Items.Add(it);
                    }
                    added += unique.Count;
                    skipped += dups.Count;
                    _selectedDeckId = deck.Id;
                }
            }

            await _store.SaveDatabaseAsync(_db);
            RefreshDashboard();
            SwitchTab("Library");
            ShowToast(skipped > 0 ? $"✅ Đã nhập {added} thẻ (bỏ qua {skipped} từ trùng)!" : $"✅ Đã nhập {added} thẻ thành công!", true);
        });
    }

    private async Task HandleImportBackupAsync(MangJpDatabase backup, bool replaceAll)
    {
        await RunWithScreenProgressAsync("📦 Đang nhập bản sao lưu & đồng bộ...", async () =>
        {
            if (replaceAll)
            {
                _db.Decks = backup.Decks.ToList();
                _db.Items = backup.Items.ToList();
                _db.LessonNotes = backup.LessonNotes.ToList();
            }
            else
            {
                var deckIdMap = new Dictionary<string, string>();
                foreach (var d in backup.Decks)
                {
                    var existing = _db.Decks.FirstOrDefault(x => x.Id == d.Id || string.Equals(x.Title, d.Title, StringComparison.OrdinalIgnoreCase));
                    if (existing != null)
                        deckIdMap[d.Id] = existing.Id;
                    else
                    {
                        _db.Decks.Add(d);
                        deckIdMap[d.Id] = d.Id;
                    }
                }
                var (uniqueItems, _) = StudyItemDeduplicator.FilterDuplicates(backup.Items, _db.Items);
                foreach (var it in uniqueItems)
                {
                    if (deckIdMap.TryGetValue(it.DeckId, out var mappedId))
                        it.DeckId = mappedId;
                    _db.Items.Add(it);
                }
                foreach (var note in backup.LessonNotes)
                {
                    if (_db.LessonNotes.All(n => n.Id != note.Id))
                        _db.LessonNotes.Add(note);
                }
            }

            await _store.SaveDatabaseAsync(_db);
            _selectedDeckId = _db.Decks.FirstOrDefault()?.Id;
            RefreshDashboard();
            SwitchTab("Library");
            ShowToast(replaceAll ? "✅ Đã khôi phục bản sao lưu thành công!" : "✅ Đã gộp bản sao lưu vào thư viện!", true);
        });
    }

    private void OnFilterClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string filter)
        {
            _activeFilter = filter;
            UpdateFilterChips();
            RenderItemsList();
        }
    }

    private void OnDeckFilterChanged(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded) RenderDecksList();
    }

    private void OnDeckWeekFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) RenderDecksList();
    }

    private void OnDeckCategoryFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) RenderDecksList();
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e) => RenderItemsList();

    private void OnThemeSelectClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag || !Enum.TryParse<AppThemeMode>(tag, out var mode))
            return;

        _settings.ThemeMode = mode;
        _store.SaveSettings(_settings);
        ThemeManager.ApplyTheme(_settings.ThemeMode);
        ((App)System.Windows.Application.Current).RefreshTrayTheme(_settings.ThemeMode);
        UpdateThemeButtons();
        NotesView.RefreshThemeColors();
        RefreshDashboard();
    }

    private void UpdateThemeButtons()
    {
        Button[] themeBtns = [ThemeSystemBtn, ThemeLightBtn, ThemeDarkBtn];
        foreach (var btn in themeBtns)
        {
            bool active = btn.Tag?.ToString() == _settings.ThemeMode.ToString();
            btn.SetResourceReference(BorderBrushProperty, active ? "AccentPrimary" : "BorderSubtle");
            btn.SetResourceReference(BackgroundProperty, active ? "AccentSoftBg" : "BgGhost");
            btn.SetResourceReference(ForegroundProperty, active ? "AccentSoftFg" : "TextPrimary");
        }
    }

    private void OnHideToTrayClick(object sender, RoutedEventArgs e)
    {
        Hide();
        TrimMemoryWhenHidden();
    }

    [DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

    private static void TrimMemoryWhenHidden()
    {
        try
        {
            GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
            SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
        }
        catch
        {
            // Best-effort memory trim
        }
    }

    private void OnReplayOnboardingClick(object sender, RoutedEventArgs e)
    {
        OnboardingView.StartTour(_settings.GeminiApiKey, _settings.MongoConnectionString, _settings.MongoDatabaseName);
    }

    private void OnTestNotificationClick(object sender, RoutedEventArgs e)
    {
        ((App)System.Windows.Application.Current).TriggerDueNotificationIfNeeded(isTest: true);
        ShowToast("Đã gửi thông báo thử (bỏ qua giờ yên lặng).", true);
    }

    private void OnSettingsTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
            SwitchSettingsSubTab(tag);
    }

    private void SwitchSettingsSubTab(string subTab)
    {
        if (!IsAdminSession() && subTab == "Ai")
            subTab = "Cloud";

        SettingsPanelAi.Visibility = subTab == "Ai" ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanelCloud.Visibility = subTab == "Cloud" ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanelNotify.Visibility = subTab == "Notify" ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanelSystem.Visibility = subTab == "System" ? Visibility.Visible : Visibility.Collapsed;

        Button[] tabs = [SetTabAiBtn, SetTabCloudBtn, SetTabNotifyBtn, SetTabSystemBtn];
        foreach (var t in tabs)
        {
            bool active = t.Tag?.ToString() == subTab;
            t.SetResourceReference(BorderBrushProperty, active ? "AccentPrimary" : "BorderSubtle");
            t.SetResourceReference(BackgroundProperty, active ? "AccentSoftBg" : "BgGhost");
            t.SetResourceReference(ForegroundProperty, active ? "AccentSoftFg" : "TextPrimary");
        }
    }

    private void OnLeadPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string mins)
            StudyLeadMinutesBox.Text = mins;
    }

    private void OnTestStudyReminderClick(object sender, RoutedEventArgs e)
    {
        var previewSettings = new AppSettings
        {
            StudyTimeReminderLeadMinutes = int.TryParse(StudyLeadMinutesBox.Text, out int m) ? Math.Clamp(m, 1, 1440) : 30,
            StudyTimeReminderTemplate = StudyReminderTemplateBox.Text.Trim()
        };
        ((App)System.Windows.Application.Current).TriggerTestStudyReminder(previewSettings);
        ShowToast("🔔 Đã gửi thông báo thử đến giờ học tiếng Nhật!", true);
    }

    private void OnCopyDonatePhoneClick(object sender, RoutedEventArgs e)
    {
        System.Windows.Clipboard.SetText("0398826650");
        ShowToast("☕ Đã copy SĐT: 0398826650 — Cảm ơn bạn đã ủng hộ Măng Định!", true);
    }

    private async void OnTestMongoClick(object sender, RoutedEventArgs e)
    {
        TestMongoBtn.IsEnabled = false;
        ReloadMongoBtn.IsEnabled = false;
        MongoProgressBar.Visibility = Visibility.Visible;
        try
        {
            var (ok, msg) = await _store.TestMongoConnectionAsync(MongoUriBox.Text.Trim(), MongoDbNameBox.Text.Trim());
            ShowToast(msg, ok);
        }
        finally
        {
            MongoProgressBar.Visibility = Visibility.Collapsed;
            TestMongoBtn.IsEnabled = true;
            ReloadMongoBtn.IsEnabled = true;
        }
    }

    private async void OnReloadMongoClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_settings.CurrentUsername))
        {
            ShowToast("🔒 Bạn đang ở chế độ Khách. Hãy đăng nhập để đồng bộ MongoDB!", false);
            return;
        }
        TestMongoBtn.IsEnabled = false;
        ReloadMongoBtn.IsEnabled = false;
        MongoProgressBar.Visibility = Visibility.Visible;
        try
        {
            _settings.MongoConnectionString = MongoUriBox.Text.Trim();
            _settings.MongoDatabaseName = string.IsNullOrWhiteSpace(MongoDbNameBox.Text) ? "HocNhatCungMangJP" : MongoDbNameBox.Text.Trim();
            _store.SaveSettings(_settings);

            _db = await Task.Run(() => _store.LoadDatabase());
            ReloadAll();
            ShowToast($"🔄 Đã làm mới dữ liệu: {_store.LastSyncMessage}", _store.IsCloudConnected);
        }
        finally
        {
            MongoProgressBar.Visibility = Visibility.Collapsed;
            TestMongoBtn.IsEnabled = true;
            ReloadMongoBtn.IsEnabled = true;
        }
    }

    private async void OnConnectGoogleClick(object sender, RoutedEventArgs e)
    {
        _settings.GoogleClientId = GoogleClientIdBox.Text.Trim();
        _settings.GoogleClientSecret = GoogleClientSecretBox.Text.Trim();
        _settings.GoogleCalendarId = string.IsNullOrWhiteSpace(GoogleCalendarIdBox.Text) ? "primary" : GoogleCalendarIdBox.Text.Trim();
        _settings.GoogleReminderMinutes = int.TryParse(GoogleReminderBox.Text, out int rMins) ? Math.Clamp(rMins, 5, 10080) : 120;
        _settings.GoogleCalendarAutoSync = GoogleAutoSyncCheckBox.IsChecked == true;
        _store.SaveSettings(_settings);

        ConnectGoogleBtn.IsEnabled = false;
        GoogleProgressBar.Visibility = Visibility.Visible;
        try
        {
            var (ok, msg) = await _gcal.AuthorizeWithBrowserAsync(_settings);
            if (ok)
            {
                _store.SaveSettings(_settings);
                ReloadAll();
            }
            ShowToast(msg, ok);
        }
        finally
        {
            GoogleProgressBar.Visibility = Visibility.Collapsed;
            ConnectGoogleBtn.IsEnabled = true;
        }
    }

    private void OnDisconnectGoogleClick(object sender, RoutedEventArgs e)
    {
        _settings.GoogleAccessToken = string.Empty;
        _settings.GoogleRefreshToken = string.Empty;
        _settings.GoogleTokenExpiry = null;
        _store.SaveSettings(_settings);
        ReloadAll();
        ShowToast("Đã ngắt kết nối Google Calendar.", true);
    }

    private void OnSaveSettingsClick(object sender, RoutedEventArgs e)
    {
        _settings.GeminiModel = string.IsNullOrWhiteSpace(ModelComboBox.Text) ? "gemini-3.5-flash-lite" : ModelComboBox.Text.Trim();
        _settings.MongoConnectionString = MongoUriBox.Text.Trim();
        _settings.MongoDatabaseName = string.IsNullOrWhiteSpace(MongoDbNameBox.Text) ? "HocNhatCungMangJP" : MongoDbNameBox.Text.Trim();
        _settings.NotificationsEnabled = NotificationsCheckBox.IsChecked == true;
        _settings.ReminderIntervalMinutes = int.TryParse(ReminderIntervalBox.Text, out int mins) ? Math.Clamp(mins, 30, 720) : 180;
        _settings.StartWithWindows = StartupCheckBox.IsChecked == true;
        _settings.GoogleClientId = GoogleClientIdBox.Text.Trim();
        _settings.GoogleClientSecret = GoogleClientSecretBox.Text.Trim();
        _settings.GoogleCalendarId = string.IsNullOrWhiteSpace(GoogleCalendarIdBox.Text) ? "primary" : GoogleCalendarIdBox.Text.Trim();
        _settings.GoogleReminderMinutes = int.TryParse(GoogleReminderBox.Text, out int gMins) ? Math.Clamp(gMins, 5, 10080) : 120;
        _settings.GoogleCalendarAutoSync = GoogleAutoSyncCheckBox.IsChecked == true;
        _settings.StudyTimeReminderEnabled = StudyReminderEnabledCheckBox.IsChecked == true;
        _settings.StudyTimeReminderLeadMinutes = int.TryParse(StudyLeadMinutesBox.Text, out int sLead) ? Math.Clamp(sLead, 1, 1440) : 30;
        _settings.StudyTimeReminderTemplate = string.IsNullOrWhiteSpace(StudyReminderTemplateBox.Text)
            ? "Sắp đến giờ học \"{title}\" lúc {time} (còn {minutes} phút)! Chuẩn bị: {prep}"
            : StudyReminderTemplateBox.Text.Trim();

        _store.SaveSettings(_settings);
        StartupManager.SetStartup(_settings.StartWithWindows);
        ((App)System.Windows.Application.Current).RefreshReminderTimer(_settings);
        ReloadAll();
        ShowToast($"✅ Đã lưu cài đặt! ({_store.LastSyncMessage})", true);
    }

    private void WireSettingsDirtyTracking()
    {
        System.Windows.Controls.TextBox[] textBoxes =
        [
            MongoUriBox, MongoDbNameBox, ReminderIntervalBox,
            GoogleClientIdBox, GoogleClientSecretBox, GoogleCalendarIdBox, GoogleReminderBox,
            StudyLeadMinutesBox, StudyReminderTemplateBox
        ];
        foreach (var tb in textBoxes)
            tb.TextChanged += (_, _) => UpdateSaveSettingsButtonVisibility();

        ModelComboBox.SelectionChanged += (_, _) =>
            Dispatcher.BeginInvoke(UpdateSaveSettingsButtonVisibility);
        ModelComboBox.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
            new RoutedEventHandler((_, _) => UpdateSaveSettingsButtonVisibility()));

        System.Windows.Controls.CheckBox[] checkBoxes =
        [
            NotificationsCheckBox, StartupCheckBox, GoogleAutoSyncCheckBox, StudyReminderEnabledCheckBox
        ];
        foreach (var cb in checkBoxes)
        {
            cb.Checked += (_, _) => UpdateSaveSettingsButtonVisibility();
            cb.Unchecked += (_, _) => UpdateSaveSettingsButtonVisibility();
        }
    }

    private void UpdateSaveSettingsButtonVisibility()
    {
        if (_isLoadingSettings) return;
        SaveSettingsBtn.Visibility = HasUnsavedSettingsChanges() ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool HasUnsavedSettingsChanges()
    {
        return (string.IsNullOrWhiteSpace(ModelComboBox.Text) ? "gemini-3.5-flash-lite" : ModelComboBox.Text.Trim()) != _settings.GeminiModel
            || MongoUriBox.Text.Trim() != (_settings.MongoConnectionString ?? "")
            || (string.IsNullOrWhiteSpace(MongoDbNameBox.Text) ? "HocNhatCungMangJP" : MongoDbNameBox.Text.Trim()) != _settings.MongoDatabaseName
            || (NotificationsCheckBox.IsChecked == true) != _settings.NotificationsEnabled
            || ReminderIntervalBox.Text.Trim() != _settings.ReminderIntervalMinutes.ToString()
            || (StartupCheckBox.IsChecked == true) != _settings.StartWithWindows
            || GoogleClientIdBox.Text.Trim() != (_settings.GoogleClientId ?? "")
            || GoogleClientSecretBox.Text.Trim() != (_settings.GoogleClientSecret ?? "")
            || (string.IsNullOrWhiteSpace(GoogleCalendarIdBox.Text) ? "primary" : GoogleCalendarIdBox.Text.Trim()) != _settings.GoogleCalendarId
            || GoogleReminderBox.Text.Trim() != _settings.GoogleReminderMinutes.ToString()
            || (GoogleAutoSyncCheckBox.IsChecked == true) != _settings.GoogleCalendarAutoSync
            || (StudyReminderEnabledCheckBox.IsChecked == true) != _settings.StudyTimeReminderEnabled
            || StudyLeadMinutesBox.Text.Trim() != _settings.StudyTimeReminderLeadMinutes.ToString()
            || StudyReminderTemplateBox.Text.Trim() != (_settings.StudyTimeReminderTemplate ?? "").Trim();
    }

    private bool _isAuthRegisterMode;

    private void UpdateAuthUi()
    {
        bool loggedIn = !string.IsNullOrWhiteSpace(_settings.CurrentUsername);
        AccountCardTitle.Text = loggedIn
            ? $"👤 {(_settings.CurrentFullName is { Length: > 0 } ? _settings.CurrentFullName : _settings.CurrentUsername)}"
            : "👤 Chế độ khách";
        AccountCardSubtitle.Text = loggedIn
            ? $"@{_settings.CurrentUsername} · {_settings.CurrentEmail}"
            : "Chưa đăng nhập tài khoản MăngJP";
        AccountActionBtn.Content = loggedIn ? "Đăng xuất" : "Đăng nhập / Đăng ký";
        AuthOverlay.Visibility = !loggedIn && !_settings.AuthSkippedAsGuest ? Visibility.Visible : Visibility.Collapsed;
        RefreshAuthMongoUi();
    }

    private void RefreshAuthMongoUi(bool forceExpand = false)
    {
        // MongoDB configuration is managed strictly inside Admin panel, never exposed on Login screen.
        AuthMongoPanel.Visibility = Visibility.Collapsed;
        AuthMongoToggleBtn.Visibility = Visibility.Collapsed;
        AuthMongoStatusText.Visibility = Visibility.Collapsed;
    }

    private void OnToggleAuthMongoClick(object sender, RoutedEventArgs e)
    {
        RefreshAuthMongoUi(forceExpand: true);
    }

    private async void OnAuthSaveMongoClick(object sender, RoutedEventArgs e)
    {
        string uri = AuthMongoUriBox.Text.Trim();
        if (!DatabaseStore.IsValidMongoUri(uri))
        {
            AuthMongoStatusText.Text = "URI không hợp lệ.";
            AuthMongoStatusText.SetResourceReference(TextBlock.ForegroundProperty, "AccentPrimary");
            AuthMongoStatusText.Visibility = Visibility.Visible;
            return;
        }

        AuthMongoSaveBtn.IsEnabled = false;
        AuthMongoStatusText.Text = "Đang kết nối...";
        AuthMongoStatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        AuthMongoStatusText.Visibility = Visibility.Visible;
        try
        {
            var (ok, msg) = await _store.TestMongoConnectionAsync(uri, _settings.MongoDatabaseName);
            if (ok)
            {
                _settings.MongoConnectionString = uri;
                _store.SaveSettings(_settings);
                MongoUriBox.Text = uri;
                AuthMongoHeaderText.Text = "☁ CSDL Cloud (MongoDB) đã kết nối";
                AuthMongoHeaderText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
                AuthMongoStatusText.Text = "✅ Đã lưu DB";
                AuthMongoStatusText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
                AuthErrorText.Visibility = Visibility.Collapsed;
            }
            else
            {
                AuthMongoStatusText.Text = msg;
                AuthMongoStatusText.SetResourceReference(TextBlock.ForegroundProperty, "AccentPrimary");
            }
        }
        finally
        {
            AuthMongoSaveBtn.IsEnabled = true;
        }
    }

    private async void OnAccountActionClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_settings.CurrentUsername))
        {
            new AuthService(_store).Logout();
            _settings = _store.LoadSettings();
            _db = await Task.Run(() => _store.LoadDatabase());
            ReloadAll();
            ShowToast("Đã đăng xuất — chuyển sang lưu cục bộ.", true);
        }
        else
        {
            AuthErrorText.Visibility = Visibility.Collapsed;
            RefreshAuthMongoUi();
            AuthOverlay.Visibility = Visibility.Visible;
        }
    }

    private void OnAuthTabLoginClick(object sender, RoutedEventArgs e)
    {
        _isAuthRegisterMode = false;
        AuthRegisterFieldsPanel.Visibility = Visibility.Collapsed;
        AuthConfirmPanel.Visibility = Visibility.Collapsed;
        AuthUserLabel.Text = "Tên đăng nhập hoặc Email";
        AuthSubmitBtn.Content = "Đăng nhập";
        AuthTabLoginBtn.Style = (Style)FindResource("PrimaryButtonStyle");
        AuthTabRegisterBtn.Style = (Style)FindResource("GhostButtonStyle");
        AuthErrorText.Visibility = Visibility.Collapsed;
    }

    private void OnAuthTabRegisterClick(object sender, RoutedEventArgs e)
    {
        _isAuthRegisterMode = true;
        AuthRegisterFieldsPanel.Visibility = Visibility.Visible;
        AuthConfirmPanel.Visibility = Visibility.Visible;
        AuthUserLabel.Text = "Tên đăng nhập";
        AuthSubmitBtn.Content = "Tạo tài khoản";
        AuthTabRegisterBtn.Style = (Style)FindResource("PrimaryButtonStyle");
        AuthTabLoginBtn.Style = (Style)FindResource("GhostButtonStyle");
        AuthErrorText.Visibility = Visibility.Collapsed;
    }

    private bool _showAuthPwd;
    private bool _showAuthConfirmPwd;

    private void OnToggleAuthPasswordClick(object sender, RoutedEventArgs e)
    {
        _showAuthPwd = !_showAuthPwd;
        if (_showAuthPwd)
        {
            AuthPasswordPlainBox.Text = AuthPasswordBox.Password;
            AuthPasswordBox.Visibility = Visibility.Collapsed;
            AuthPasswordPlainBox.Visibility = Visibility.Visible;
            AuthTogglePwdBtn.Content = "🙈";
        }
        else
        {
            AuthPasswordBox.Password = AuthPasswordPlainBox.Text;
            AuthPasswordPlainBox.Visibility = Visibility.Collapsed;
            AuthPasswordBox.Visibility = Visibility.Visible;
            AuthTogglePwdBtn.Content = "👁";
        }
    }

    private void OnToggleAuthConfirmPasswordClick(object sender, RoutedEventArgs e)
    {
        _showAuthConfirmPwd = !_showAuthConfirmPwd;
        if (_showAuthConfirmPwd)
        {
            AuthConfirmPasswordPlainBox.Text = AuthConfirmPasswordBox.Password;
            AuthConfirmPasswordBox.Visibility = Visibility.Collapsed;
            AuthConfirmPasswordPlainBox.Visibility = Visibility.Visible;
            AuthToggleConfirmPwdBtn.Content = "🙈";
        }
        else
        {
            AuthConfirmPasswordBox.Password = AuthConfirmPasswordPlainBox.Text;
            AuthConfirmPasswordPlainBox.Visibility = Visibility.Collapsed;
            AuthConfirmPasswordBox.Visibility = Visibility.Visible;
            AuthToggleConfirmPwdBtn.Content = "👁";
        }
    }

    private async void OnAuthSubmitClick(object sender, RoutedEventArgs e)
    {
        AuthErrorText.Visibility = Visibility.Collapsed;
        string user = AuthUsernameBox.Text;
        string name = AuthFullNameBox.Text;
        string email = AuthEmailBox.Text;
        string pass = _showAuthPwd ? AuthPasswordPlainBox.Text : AuthPasswordBox.Password;
        string confirmPass = _showAuthConfirmPwd ? AuthConfirmPasswordPlainBox.Text : AuthConfirmPasswordBox.Password;
        bool isReg = _isAuthRegisterMode;

        if (isReg && pass != confirmPass)
        {
            AuthErrorText.Text = "Mật khẩu nhập lại không khớp.";
            AuthErrorText.Visibility = Visibility.Visible;
            return;
        }

        AuthSubmitBtn.IsEnabled = false;
        AuthProgressBar.Visibility = Visibility.Visible;
        try
        {
            var res = await Task.Run(() =>
            {
                var auth = new AuthService(_store);
                return isReg ? auth.Register(user, name, email, pass) : auth.Login(user, pass);
            });

            if (res.Success)
            {
                _settings = _store.LoadSettings();
                AuthPasswordBox.Password = string.Empty;
                AuthPasswordPlainBox.Text = string.Empty;
                AuthConfirmPasswordBox.Password = string.Empty;
                AuthConfirmPasswordPlainBox.Text = string.Empty;
                AuthOverlay.Visibility = Visibility.Collapsed;
                await SyncSystemGeminiFromDbAsync();
                var syncedDb = await Task.Run(() => _store.LoadDatabase());
                ReloadAll(syncedDb);
                ShowToast($"{res.Message} ({_store.LastSyncMessage})", true);
                await PromptMongoSyncAfterInstallIfNeededAsync();
            }
            else
            {
                if (!DatabaseStore.IsValidMongoUri(_settings.MongoConnectionString) && res.Message == "Tài khoản không tồn tại.")
                {
                    AuthErrorText.Text = "Tài khoản không tồn tại. Chưa kết nối Server Cơ sở dữ liệu — vui lòng liên hệ Admin để cấu hình.";
                }
                else
                {
                    AuthErrorText.Text = res.Message;
                }
                AuthErrorText.Visibility = Visibility.Visible;
            }
        }
        finally
        {
            AuthProgressBar.Visibility = Visibility.Collapsed;
            AuthSubmitBtn.IsEnabled = true;
        }
    }

    private void OnOpenForgotPasswordClick(object sender, RoutedEventArgs e)
    {
        AuthTabLoginBtn.Visibility = Visibility.Collapsed;
        AuthTabRegisterBtn.Visibility = Visibility.Collapsed;
        AuthUserLabel.Visibility = Visibility.Collapsed;
        AuthUsernameBox.Visibility = Visibility.Collapsed;
        AuthRegisterFieldsPanel.Visibility = Visibility.Collapsed;
        AuthConfirmPanel.Visibility = Visibility.Collapsed;
        AuthPasswordPanel.Visibility = Visibility.Collapsed;
        AuthSubmitBtn.Visibility = Visibility.Collapsed;
        AuthForgotLinkBtn.Visibility = Visibility.Collapsed;
        AuthGuestBtn.Visibility = Visibility.Collapsed;
        AuthErrorText.Visibility = Visibility.Collapsed;
        ForgotStatusText.Visibility = Visibility.Collapsed;
        AuthMongoPanel.Visibility = Visibility.Collapsed;
        AuthMongoToggleBtn.Visibility = Visibility.Collapsed;
        AuthForgotPanel.Visibility = Visibility.Visible;
    }

    private void OnBackToLoginClick(object sender, RoutedEventArgs e)
    {
        AuthForgotPanel.Visibility = Visibility.Collapsed;
        AuthTabLoginBtn.Visibility = Visibility.Visible;
        AuthTabRegisterBtn.Visibility = Visibility.Visible;
        AuthUserLabel.Visibility = Visibility.Visible;
        AuthUsernameBox.Visibility = Visibility.Visible;
        AuthPasswordPanel.Visibility = Visibility.Visible;
        AuthSubmitBtn.Visibility = Visibility.Visible;
        AuthForgotLinkBtn.Visibility = Visibility.Visible;
        AuthGuestBtn.Visibility = Visibility.Visible;
        RefreshAuthMongoUi();
        OnAuthTabLoginClick(sender, e);
    }

    private void OnCopyAdminPhoneClick(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText("0398826650");
            ForgotStatusText.Text = "✅ Đã sao chép SĐT/Zalo Admin: 0398826650";
            ForgotStatusText.Foreground = (Brush)FindResource("SuccessFg");
            ForgotStatusText.Visibility = Visibility.Visible;
        }
        catch { }
    }

    private void OnAuthGuestClick(object sender, RoutedEventArgs e)
    {
        new AuthService(_store).ContinueAsGuest();
        _settings = _store.LoadSettings();
        AuthOverlay.Visibility = Visibility.Collapsed;
        ReloadAll();
        ShowToast("Đang dùng chế độ Khách (chỉ lưu cục bộ trên máy).", true);
    }

    private void ShowToast(string message, bool isSuccess)
    {
        _toastFilePath = null;
        ToastActionsPanel.Visibility = Visibility.Collapsed;
        ToastText.Text = message;
        ToastBanner.Background = (Brush)FindResource(isSuccess ? "ToastSuccessBg" : "ToastErrorBg");
        ToastText.Foreground = (Brush)FindResource(isSuccess ? "ToastSuccessFg" : "ToastErrorFg");
        ToastBanner.Visibility = Visibility.Visible;
        UiAnimations.AnimateToastIn(ToastBanner);
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(3.2);
        _toastTimer.Start();
    }

    private void ShowExportToast(string message, string filePath)
    {
        _toastFilePath = filePath;
        ToastActionsPanel.Visibility = Visibility.Visible;
        ToastText.Text = message;
        ToastBanner.Background = (Brush)FindResource("ToastSuccessBg");
        ToastText.Foreground = (Brush)FindResource("ToastSuccessFg");
        ToastBanner.Visibility = Visibility.Visible;
        UiAnimations.AnimateToastIn(ToastBanner);
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(8.0);
        _toastTimer.Start();
    }

    private void OnToastOpenFolderClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_toastFilePath)) return;
        try
        {
            if (System.IO.File.Exists(_toastFilePath))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{_toastFilePath}\"") { UseShellExecute = true });
            else if (System.IO.Path.GetDirectoryName(_toastFilePath) is string dir && System.IO.Directory.Exists(dir))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
        }
        catch { }
    }

    private void OnToastOpenFileClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_toastFilePath) || !System.IO.File.Exists(_toastFilePath)) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_toastFilePath) { UseShellExecute = true });
        }
        catch { }
    }

    private static string JustInstalledMarkerPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MangJP",
        ".just_installed");

    private bool ShouldPromptMongoSyncAfterInstall()
    {
        if (System.IO.File.Exists(JustInstalledMarkerPath))
            return true;
        return !string.Equals(_settings.LastPromptedMongoVersion, CurrentAppVersion, StringComparison.Ordinal);
    }

    private async Task PromptMongoSyncAfterInstallIfNeededAsync()
    {
        if (string.IsNullOrWhiteSpace(_settings.CurrentUsername))
            return;
        if (!ShouldPromptMongoSyncAfterInstall())
            return;

        try
        {
            if (System.IO.File.Exists(JustInstalledMarkerPath))
                System.IO.File.Delete(JustInstalledMarkerPath);
        }
        catch { }

        _settings.LastPromptedMongoVersion = CurrentAppVersion;
        _store.SaveSettings(_settings);

        bool confirm = ConfirmDialog.Show(
            this,
            "☁ Cập nhật dữ liệu trực tuyến",
            "Đăng nhập thành công! Bạn có muốn tải dữ liệu mới nhất từ tài khoản trực tuyến không?",
            "Cập nhật ngay");

        if (!confirm)
            return;

        var freshDb = await Task.Run(() => _store.LoadDatabase());
        ReloadAll(freshDb);
        ShowToast(
            _store.IsCloudConnected
                ? $"☁ Đã cập nhật dữ liệu trực tuyến ({_store.LastSyncMessage})"
                : $"⚠ Không thể kết nối đồng bộ trực tuyến: {_store.LastSyncMessage}",
            _store.IsCloudConnected);
    }
}
