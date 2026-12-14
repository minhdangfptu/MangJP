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

namespace MangJP.App;

public partial class MainWindow : Window
{
    private readonly DatabaseStore _store;
    private readonly GoogleCalendarService _gcal = new();
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3.2) };
    private CancellationTokenSource? _cloudSaveCts;

    private MangJpDatabase _db = new();
    private AppSettings _settings = new();
    private string? _selectedDeckId;
    private string _activeFilter = "All";
    private bool _allowRealClose;
    private bool _isSidebarCollapsed;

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
        ImportView.ShowToast = ShowToast;
        ImportView.OnDeckSaved = HandleDeckSaved;

        ArenaView.ShowToast = ShowToast;
        ArenaView.OnItemReviewed = HandleItemReviewed;
        ArenaView.OnMatchBestTime = HandleMatchBestTime;
        ArenaView.OnRequestBackToLibrary = () => SwitchTab("Library");

        NotesView.ShowToast = ShowToast;
        NotesView.OnSaveNoteRequested = HandleSaveLessonNote;
        NotesView.OnDeleteNoteRequested = HandleDeleteLessonNote;
        NotesView.OnSendTextToAiRequested = text =>
        {
            ImportView.LoadTextForAi(text);
            SwitchTab("Import");
            ShowToast("✨ Đã chuyển nội dung ghi chép sang Nhập AI!", true);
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

        OnboardingView.OnCompleted = enteredApiKey =>
        {
            _settings.HasCompletedOnboarding = true;
            if (!string.IsNullOrWhiteSpace(enteredApiKey))
            {
                _settings.GeminiApiKey = enteredApiKey;
                ApiKeyBox.Text = enteredApiKey;
            }
            _store.SaveSettings(_settings);
            ShowToast("🌸 Chào mừng bạn đến với MăngJP! Chúc bạn học tốt!", true);
        };

        ReloadAll(preloadedDb);
        SwitchTab("Notes");
        SwitchSettingsSubTab("Ai");

        if (!_settings.HasCompletedOnboarding)
        {
            OnboardingView.StartTour(_settings.GeminiApiKey);
        }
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
        var dueQueue = SpacedRepetitionEngine.BuildSmartReviewQueue(_db.Items, DateTime.Now);
        if (dueQueue.Count == 0)
        {
            ShowToast("Tuyệt vời! Bạn không có từ nào cần ôn lúc này.", true);
            return;
        }
        SwitchTab("SmartReview");
        ArenaView.StartSession("⚡ Ôn tập thông minh (SRS)", null, dueQueue, StudyMode.Flashcard);
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_allowRealClose) return;
        e.Cancel = true;
        Hide();
        TrimMemoryWhenHidden();
    }

    private void ReloadAll(MangJpDatabase? preloadedDb = null)
    {
        _db = preloadedDb ?? _store.LoadDatabase();
        _settings = _store.LoadSettings();

        UpdateThemeButtons();
        ApiKeyBox.Text = _settings.GeminiApiKey;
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
        HeaderSyncText.Text = _store.IsCloudConnected ? "☁ MongoDB Atlas" : "💾 Cục bộ";
        UpdateAuthUi();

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
        NavDueBadge.Visibility = summary.TotalDueCount > 0 ? Visibility.Visible : Visibility.Collapsed;

        StatForgottenText.Text = summary.ForgottenCount.ToString();
        StatDueText.Text = summary.MemorizedDueCount.ToString();
        StatMasteredText.Text = summary.MasteredCount.ToString();
        StatTotalText.Text = $"{summary.TotalCount} / {reviewsToday}";

        if (summary.TotalDueCount > 0)
        {
            DueBanner.Visibility = Visibility.Visible;
            DueBannerTitle.Text = $"🔔 Bạn có {summary.ForgottenCount} từ chưa nhớ & {summary.MemorizedDueCount} từ đến hạn ôn (SRS)!";
            DueBannerSub.Text = "Hệ thống Spaced Repetition tự động ưu tiên các từ hay quên trước.";
        }
        else
        {
            DueBanner.Visibility = Visibility.Collapsed;
        }

        UpdateFilterChips();
        RenderDecksList();
        RenderItemsList();
        NotesView.LoadNotes(_db.LessonNotes);
        CalendarView.LoadData(_db.LessonNotes, _settings);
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

        foreach (var deck in _db.Decks.OrderByDescending(d => d.CreatedAt))
        {
            var deckItems = _db.Items.Where(i => i.DeckId == deck.Id).ToList();
            int mastered = deckItems.Count(i => i.Status == MasteryStatus.Mastered);
            int forgotten = deckItems.Count(i => i.IsForgotten);
            int due = deckItems.Count(i => i.IsMemorizedDue(now));
            bool isSelected = deck.Id == _selectedDeckId;

            var card = new Border
            {
                Background = (Brush)FindResource(isSelected ? "BgCardHover" : "BgCard"),
                BorderBrush = (Brush)FindResource(isSelected ? "BorderSubtle" : "BorderDivider"),
                BorderThickness = new Thickness(isSelected ? 1 : 0.75),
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
            headerRow.Children.Add(new TextBlock
            {
                Text = deck.Title,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("TextPrimary"),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            headerRow.Children.Add(new TextBlock
            {
                Text = $"{deckItems.Count} thẻ · {mastered} thuộc",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("AccentSoftFg"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            });
            stack.Children.Add(headerRow);

            string sub = $"🔴 {forgotten} chưa nhớ  ·  🟡 {due} đến hạn  ·  {deck.CreatedAt:dd/MM/yyyy}";
            if (deck.BestMatchSeconds is double best)
                sub += $"  ·  🏆 Match: {best:F1}s";

            stack.Children.Add(new TextBlock
            {
                Text = sub,
                FontSize = 11.5,
                Foreground = (Brush)FindResource("TextSecondary"),
                Margin = new Thickness(0, 4, 0, 8)
            });

            // Mastery Progress Bar
            double ratio = deckItems.Count == 0 ? 0 : (double)mastered / deckItems.Count;
            var progressBg = new Border
            {
                Height = 5,
                CornerRadius = new CornerRadius(2.5),
                Background = (Brush)FindResource("BgGhost"),
                Margin = new Thickness(0, 0, 0, 10),
                Child = new Border
                {
                    Height = 5,
                    CornerRadius = new CornerRadius(2.5),
                    Background = (Brush)FindResource("AccentPrimary"),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    Width = Math.Max(0, 320 * ratio)
                }
            };
            stack.Children.Add(progressBg);

            var actions = new WrapPanel();
            actions.Children.Add(CreateDeckActionBtn("🃏 Flashcard", () => StartDeckStudy(deck, StudyMode.Flashcard)));
            actions.Children.Add(CreateDeckActionBtn("🔘 Trắc nghiệm", () => StartDeckStudy(deck, StudyMode.MultipleChoice)));
            actions.Children.Add(CreateDeckActionBtn("✍ Điền từ", () => StartDeckStudy(deck, StudyMode.Written)));
            actions.Children.Add(CreateDeckActionBtn("⚡ Kết hợp", () => StartDeckStudy(deck, StudyMode.Combined)));
            actions.Children.Add(CreateDeckActionBtn("🎮 Ghép thẻ", () => StartDeckStudy(deck, StudyMode.Match)));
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

            var speakBtn = new Button { Content = "🔊", Style = (Style)FindResource("MiniActionButtonStyle"), Margin = new Thickness(6, 0, 4, 0) };
            speakBtn.Click += (_, _) => JapaneseTtsService.SpeakAsync(string.IsNullOrWhiteSpace(item.Reading) ? item.Term : item.Reading);
            right.Children.Add(speakBtn);

            var delBtn = new Button { Content = "✕", Style = (Style)FindResource("MiniActionButtonStyle") };
            delBtn.Click += (_, _) => DeleteItem(item);
            right.Children.Add(delBtn);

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
            Padding = new Thickness(7, 2, 7, 2),
            Child = new TextBlock
            {
                Text = text,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource(fgKey)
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

    private void HandleDeckSaved(string title, List<StudyItem> items)
    {
        var deck = new StudyDeck { Title = title, CreatedAt = DateTime.Now };
        foreach (var item in items)
        {
            item.DeckId = deck.Id;
            item.CreatedAt = DateTime.Now;
            _db.Items.Add(item);
        }
        _db.Decks.Add(deck);
        _store.SaveDatabase(_db);

        _selectedDeckId = deck.Id;
        RefreshDashboard();
        SwitchTab("Library");
        ShowToast($"✅ Đã lưu bộ '{title}' với {items.Count} thẻ!", true);
    }

    private void HandleItemReviewed(StudyItem item, ReviewRating rating)
    {
        var now = DateTime.Now;
        SpacedRepetitionEngine.ApplyReview(item, rating, now);
        SpacedRepetitionEngine.RecordStudyActivity(_db, now);
        RefreshDashboard();

        // Save locally immediately and sync to MongoDB Atlas asynchronously so UI never lags
        _cloudSaveCts?.Cancel();
        _cloudSaveCts = new CancellationTokenSource();
        var token = _cloudSaveCts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(350, token);
                if (!token.IsCancellationRequested)
                    _store.SaveDatabase(_db);
            }
            catch (TaskCanceledException) { }
        }, token);
    }

    private void HandleMatchBestTime(StudyDeck deck, double seconds)
    {
        deck.BestMatchSeconds = seconds;
        _store.SaveDatabase(_db);
        RefreshDashboard();
    }

    private void DeleteDeck(StudyDeck deck)
    {
        _db.Decks.RemoveAll(d => d.Id == deck.Id);
        _db.Items.RemoveAll(i => i.DeckId == deck.Id);
        _store.SaveDatabase(_db);
        if (_selectedDeckId == deck.Id)
            _selectedDeckId = _db.Decks.FirstOrDefault()?.Id;
        RefreshDashboard();
        ShowToast($"Đã xóa bộ '{deck.Title}'.", true);
    }

    private void DeleteItem(StudyItem item)
    {
        _db.Items.RemoveAll(i => i.Id == item.Id);
        _store.SaveDatabase(_db);
        RefreshDashboard();
    }

    private async void HandleSaveLessonNote(LessonNote note)
    {
        UpsertLocalNote(note);

        if (_settings.GoogleCalendarAutoSync && GoogleCalendarService.IsConnected(_settings))
        {
            var res = await _gcal.UpsertLessonEventAsync(_settings, note);
            if (res.Success && !string.IsNullOrWhiteSpace(res.EventId))
            {
                note.GoogleEventId = res.EventId;
                UpsertLocalNote(note);
                _store.SaveSettings(_settings);
                ShowToast($"✅ Đã lưu & đồng bộ Google Calendar (nhắc trước {_settings.GoogleReminderMinutes}p)!", true);
            }
        }
    }

    private void HandleCalendarNoteUpsert(LessonNote note)
    {
        UpsertLocalNote(note);
        NotesView.LoadNotes(_db.LessonNotes);
    }

    private void UpsertLocalNote(LessonNote note)
    {
        int idx = _db.LessonNotes.FindIndex(n => n.Id == note.Id);
        if (idx >= 0)
            _db.LessonNotes[idx] = note;
        else
            _db.LessonNotes.Add(note);

        _store.SaveDatabase(_db);
        NavNotesCountText.Text = _db.LessonNotes.Count.ToString();
        CalendarView.LoadData(_db.LessonNotes, _settings);
    }

    private void HandleDeleteLessonNote(LessonNote note)
    {
        _db.LessonNotes.RemoveAll(n => n.Id == note.Id);
        _store.SaveDatabase(_db);
        NavNotesCountText.Text = _db.LessonNotes.Count.ToString();
        NotesView.LoadNotes(_db.LessonNotes);
        CalendarView.LoadData(_db.LessonNotes, _settings);
    }

    private void SwitchTab(string tab)
    {
        LibraryView.Visibility = tab == "Library" ? Visibility.Visible : Visibility.Collapsed;
        ImportView.Visibility = tab == "Import" ? Visibility.Visible : Visibility.Collapsed;
        ArenaView.Visibility = (tab == "Arena" || tab == "SmartReview") ? Visibility.Visible : Visibility.Collapsed;
        NotesView.Visibility = tab == "Notes" ? Visibility.Visible : Visibility.Collapsed;
        CalendarView.Visibility = tab == "Calendar" ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = tab == "Settings" ? Visibility.Visible : Visibility.Collapsed;

        UIElement activeView = tab switch
        {
            "Import" => ImportView,
            "Arena" or "SmartReview" => ArenaView,
            "Notes" => NotesView,
            "Calendar" => CalendarView,
            "Settings" => SettingsView,
            _ => LibraryView
        };
        UiAnimations.AnimateViewEntrance(activeView);

        Button[] navs = [NavLibraryBtn, NavSmartReviewBtn, NavImportBtn, NavArenaBtn, NavNotesBtn, NavCalendarBtn, NavSettingsBtn];
        foreach (var btn in navs)
        {
            bool active = btn.Tag?.ToString() == tab;
            if (active)
            {
                btn.SetResourceReference(BackgroundProperty, "AccentSoftBg");
                btn.SetResourceReference(ForegroundProperty, "AccentSoftFg");
            }
            else
            {
                btn.ClearValue(BackgroundProperty);
                btn.SetResourceReference(ForegroundProperty, "TextSecondary");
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
        SidebarColumn.Width = new GridLength(_isSidebarCollapsed ? 66 : 244);

        var vis = _isSidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
        BrandTextPanel.Visibility = vis;
        SyncBadgeBorder.Visibility = vis;
        NavGroupStudyLabel.Visibility = vis;
        NavGroupSysLabel.Visibility = vis;
        StreakCardBorder.Visibility = vis;

        NavNotesBadge.Visibility = vis;
        NavLibraryBadge.Visibility = vis;
        if (_isSidebarCollapsed)
            NavDueBadge.Visibility = Visibility.Collapsed;
        else
            RefreshDashboard();

        NavNotesLabel.Text = _isSidebarCollapsed ? "📓" : "📓  Ghi chép bài học";
        NavLibraryLabel.Text = _isSidebarCollapsed ? "📚" : "📚  Thư viện & Bộ từ";
        NavSmartLabel.Text = _isSidebarCollapsed ? "⚡" : "⚡  Ôn tập thông minh";
        NavImportLabel.Text = _isSidebarCollapsed ? "✨" : "✨  Nhập AI (Ảnh / Chữ)";
        NavArenaLabel.Text = _isSidebarCollapsed ? "🎯" : "🎯  Đấu trường Học";
        NavCalendarLabel.Text = _isSidebarCollapsed ? "📅" : "📅  Lịch học";
        NavSettingsLabel.Text = _isSidebarCollapsed ? "⚙" : "⚙  Cài đặt & Cloud";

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

    private void OnFilterClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string filter)
        {
            _activeFilter = filter;
            UpdateFilterChips();
            RenderItemsList();
        }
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
        OnboardingView.StartTour(_settings.GeminiApiKey);
    }

    private void OnTestNotificationClick(object sender, RoutedEventArgs e)
    {
        ((App)System.Windows.Application.Current).TriggerDueNotificationIfNeeded();
        ShowToast("Đã kiểm tra & gửi thông báo nếu có từ đến hạn.", true);
    }

    private void OnSettingsTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
            SwitchSettingsSubTab(tag);
    }

    private void SwitchSettingsSubTab(string subTab)
    {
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
        var (ok, msg) = await _store.TestMongoConnectionAsync(MongoUriBox.Text.Trim(), MongoDbNameBox.Text.Trim());
        TestMongoBtn.IsEnabled = true;
        ShowToast(msg, ok);
    }

    private async void OnReloadMongoClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_settings.CurrentUsername))
        {
            ShowToast("🔒 Bạn đang ở chế độ Khách. Hãy đăng nhập để đồng bộ MongoDB!", false);
            return;
        }
        ReloadMongoBtn.IsEnabled = false;
        _settings.MongoConnectionString = MongoUriBox.Text.Trim();
        _settings.MongoDatabaseName = string.IsNullOrWhiteSpace(MongoDbNameBox.Text) ? "HocNhatCungMangJP" : MongoDbNameBox.Text.Trim();
        _store.SaveSettings(_settings);

        _db = await Task.Run(() => _store.LoadDatabase());
        ReloadAll();
        ReloadMongoBtn.IsEnabled = true;
        ShowToast($"🔄 Đã làm mới dữ liệu: {_store.LastSyncMessage}", _store.IsCloudConnected);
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
        _settings.GeminiApiKey = ApiKeyBox.Text.Trim();
        _settings.GeminiModel = string.IsNullOrWhiteSpace(ModelComboBox.Text) ? "gemini-3.5-flash-lite" : ModelComboBox.Text.Trim();
        _settings.MongoConnectionString = MongoUriBox.Text.Trim();
        _settings.MongoDatabaseName = string.IsNullOrWhiteSpace(MongoDbNameBox.Text) ? "HocNhatCungMangJP" : MongoDbNameBox.Text.Trim();
        _settings.NotificationsEnabled = NotificationsCheckBox.IsChecked == true;
        _settings.ReminderIntervalMinutes = int.TryParse(ReminderIntervalBox.Text, out int mins) ? Math.Clamp(mins, 5, 240) : 30;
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
        var res = await Task.Run(() =>
        {
            var auth = new AuthService(_store);
            return isReg ? auth.Register(user, name, email, pass) : auth.Login(user, pass);
        });

        AuthSubmitBtn.IsEnabled = true;
        if (res.Success)
        {
            _settings = _store.LoadSettings();
            AuthPasswordBox.Password = string.Empty;
            AuthPasswordPlainBox.Text = string.Empty;
            AuthConfirmPasswordBox.Password = string.Empty;
            AuthConfirmPasswordPlainBox.Text = string.Empty;
            AuthOverlay.Visibility = Visibility.Collapsed;
            var syncedDb = await Task.Run(() => _store.LoadDatabase());
            ReloadAll(syncedDb);
            ShowToast($"{res.Message} ({_store.LastSyncMessage})", true);
        }
        else
        {
            AuthErrorText.Text = res.Message;
            AuthErrorText.Visibility = Visibility.Visible;
        }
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
        ToastText.Text = message;
        ToastBanner.Background = (Brush)FindResource(isSuccess ? "ToastSuccessBg" : "ToastErrorBg");
        ToastText.Foreground = (Brush)FindResource(isSuccess ? "ToastSuccessFg" : "ToastErrorFg");
        ToastBanner.Visibility = Visibility.Visible;
        UiAnimations.AnimateToastIn(ToastBanner);
        _toastTimer.Stop();
        _toastTimer.Start();
    }
}
