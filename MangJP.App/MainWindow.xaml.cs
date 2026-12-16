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
    private const string CurrentAppVersion = "MDJP_Ver_1.8.1";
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
    private bool _isLoadingSettings;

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

        DictionaryView.GetSettings = () => _settings;
        DictionaryView.GetExistingItems = () => _db.Items;
        DictionaryView.GetExistingDecks = () => _db.Decks;
        DictionaryView.OnSaveWord = HandleDictionaryWordSaved;
        DictionaryView.ShowToast = ShowToast;

        ArenaView.ShowToast = ShowToast;
        ArenaView.OnItemReviewed = HandleItemReviewed;
        ArenaView.OnMatchBestTime = HandleMatchBestTime;
        ArenaView.OnRequestBackToLibrary = () => SwitchTab("Library");

        NotesView.GetSettings = () => _settings;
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

        WireSettingsDirtyTracking();
        ReloadAll(preloadedDb);
        SwitchTab("Notes");
        SwitchSettingsSubTab("Ai");

        if (!_settings.HasCompletedOnboarding)
        {
            OnboardingView.StartTour(_settings.GeminiApiKey);
        }

        Loaded += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_settings.CurrentUsername) && _settings.HasCompletedOnboarding)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, async () =>
                    await PromptMongoSyncAfterInstallIfNeededAsync());
            }
        };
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
        if (_allowRealClose) return;
        e.Cancel = true;
        Hide();
        TrimMemoryWhenHidden();
    }

    private void ReloadAll(MangJpDatabase? preloadedDb = null)
    {
        _db = preloadedDb ?? _store.LoadDatabase();
        _settings = _store.LoadSettings();

        _isLoadingSettings = true;
        try
        {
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
            SmtpEmailBox.Text = _settings.SmtpEmail;
            SmtpAppPasswordBox.Text = _settings.SmtpAppPassword;
            ResendApiKeyBox.Text = _settings.ResendApiKey;
            ResendFromBox.Text = _settings.ResendFromEmail;
            SettingsGoogleStatusText.Text = GoogleCalendarService.IsConnected(_settings) ? "✅ Đã kết nối Google Calendar" : "⚪ Chưa kết nối";
            HeaderSyncText.Text = _store.IsCloudConnected ? "☁ MongoDB Atlas" : "💾 Cục bộ";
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
                sub += $"  ·  🏆 Match: {best:F1}s";

            stack.Children.Add(new TextBlock
            {
                Text = sub,
                FontSize = 11.5,
                Foreground = (Brush)FindResource("TextSecondary"),
                Margin = new Thickness(0, 4, 0, 8)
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
            actions.Children.Add(CreateDeckActionBtn("✍ Điền từ", () => StartDeckStudy(deck, StudyMode.Written)));
            actions.Children.Add(CreateDeckActionBtn("⚡ Kết hợp", () => StartDeckStudy(deck, StudyMode.Combined)));
            actions.Children.Add(CreateDeckActionBtn("🎮 Ghép thẻ", () => StartDeckStudy(deck, StudyMode.Match)));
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

            var speakBtn = new Button { Content = "🔊", Style = (Style)FindResource("MiniActionButtonStyle"), Margin = new Thickness(6, 0, 4, 0) };
            speakBtn.Click += (_, _) => JapaneseTtsService.SpeakAsync(string.IsNullOrWhiteSpace(item.Reading) ? item.Term : item.Reading);
            right.Children.Add(speakBtn);

            var editBtn = new Button { Content = "✏", Style = (Style)FindResource("MiniActionButtonStyle"), Margin = new Thickness(0, 0, 4, 0) };
            editBtn.Click += (_, _) => EditItem(item);
            right.Children.Add(editBtn);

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

    private void HandleDeckSaved(string? existingDeckId, string title, DeckCategory category, List<StudyItem> items)
    {
        var (uniqueItems, duplicateItems) = StudyItemDeduplicator.FilterDuplicates(items, _db.Items);
        if (uniqueItems.Count == 0)
        {
            ShowToast($"⚠ Tất cả {items.Count} từ đều đã có trong thư viện, không lưu trùng!", false);
            return;
        }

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
        _store.SaveDatabase(_db);

        _selectedDeckId = deck.Id;
        RefreshDashboard();
        ImportView.SetExistingDecks(_db.Decks);
        SwitchTab("Library");
        string skippedNote = duplicateItems.Count > 0 ? $" (bỏ qua {duplicateItems.Count} từ trùng)" : "";
        ShowToast(isNew
            ? $"✅ Đã lưu bộ '{deck.Title}' với {uniqueItems.Count} thẻ{skippedNote}!"
            : $"✅ Đã thêm {uniqueItems.Count} thẻ vào bộ '{deck.Title}'{skippedNote}!", true);
    }

    private void HandleDictionaryWordSaved(StudyItem item, string? existingDeckId, string? newDeckTitle)
    {
        var (uniqueItems, _) = StudyItemDeduplicator.FilterDuplicates([item], _db.Items);
        if (uniqueItems.Count == 0)
        {
            ShowToast($"⚠ Từ \"{item.Term}\" đã có sẵn trong thư viện, không lưu trùng!", false);
            return;
        }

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
        _store.SaveDatabase(_db);
        _selectedDeckId = deck.Id;
        RefreshDashboard();
        ImportView.SetExistingDecks(_db.Decks);
        ShowToast($"💾 Đã lưu '{copy.Term}' vào '{deck.Title}'!", true);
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
        int count = _db.Items.Count(i => i.DeckId == deck.Id);
        if (!Views.ConfirmDialog.Show(this, "Xác nhận xóa bộ từ",
                $"Bạn có chắc muốn xóa bộ \"{deck.Title}\" ({count} thẻ)? Hành động này không thể hoàn tác.",
                "Xóa bộ"))
            return;

        _db.Decks.RemoveAll(d => d.Id == deck.Id);
        _db.Items.RemoveAll(i => i.DeckId == deck.Id);
        _store.SaveDatabase(_db);
        if (_selectedDeckId == deck.Id)
            _selectedDeckId = _db.Decks.FirstOrDefault()?.Id;
        RefreshDashboard();
        ShowToast($"Đã xóa bộ '{deck.Title}'.", true);
    }

    private void OnCreateDeckClick(object sender, RoutedEventArgs e) => ShowDeckDialog(null);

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
        save.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(titleBox.Text)) return;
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

            _store.SaveDatabase(_db);
            RefreshDashboard();
            ShowToast(isNew ? "✅ Đã tạo bộ thẻ mới!" : "✅ Đã cập nhật bộ thẻ!", true);
            dlg.Close();
        };
        btns.Children.Add(cancel);
        btns.Children.Add(save);
        panel.Children.Add(btns);
        dlg.Content = panel;
        dlg.ShowDialog();
    }

    private void EditItem(StudyItem item)
    {
        var dlg = new Window
        {
            Owner = this,
            Title = "Sửa thẻ học",
            Width = 460,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = (Brush)FindResource("BgCard"),
            Foreground = (Brush)FindResource("TextPrimary")
        };
        var panel = new StackPanel { Margin = new Thickness(20) };
        System.Windows.Controls.TextBox AddField(string label, string value, int height = 36)
        {
            panel.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = (Brush)FindResource("TextSecondary") });
            var tb = new System.Windows.Controls.TextBox { Text = value, Style = (Style)FindResource("ModernTextBoxStyle"), Height = height, VerticalContentAlignment = height > 40 ? VerticalAlignment.Top : VerticalAlignment.Center, TextWrapping = height > 40 ? TextWrapping.Wrap : TextWrapping.NoWrap, Margin = new Thickness(0, 5, 0, 10) };
            panel.Children.Add(tb);
            return tb;
        }
        var termBox = AddField("Từ / Mẫu câu (JP)", item.Term);
        var readingBox = AddField("Cách đọc (Kana)", item.Reading);
        var meaningBox = AddField("Nghĩa tiếng Việt", item.Meaning);
        var exJpBox = AddField("Ví dụ (JP)", item.ExampleJp);
        var exViBox = AddField("Ví dụ (VI)", item.ExampleVi);
        var noteBox = AddField("Ghi chú", item.Note, 56);

        var btns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        var cancel = new Button { Content = "Hủy", Style = (Style)FindResource("GhostButtonStyle"), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => dlg.Close();
        var save = new Button { Content = "Lưu thẻ", Style = (Style)FindResource("PrimaryButtonStyle") };
        save.Click += (_, _) =>
        {
            item.Term = termBox.Text.Trim();
            item.Reading = readingBox.Text.Trim();
            item.Meaning = meaningBox.Text.Trim();
            item.ExampleJp = exJpBox.Text.Trim();
            item.ExampleVi = exViBox.Text.Trim();
            item.Note = noteBox.Text.Trim();
            _store.SaveDatabase(_db);
            RefreshDashboard();
            ShowToast("Đã cập nhật thẻ!", true);
            dlg.Close();
        };
        btns.Children.Add(cancel);
        btns.Children.Add(save);
        panel.Children.Add(btns);
        dlg.Content = panel;
        dlg.ShowDialog();
    }

    private void DeleteItem(StudyItem item)
    {
        if (!Views.ConfirmDialog.Show(this, "Xác nhận xóa thẻ",
                $"Bạn có chắc muốn xóa thẻ \"{item.Term}\" ({item.Meaning})?",
                "Xóa thẻ"))
            return;

        _db.Items.RemoveAll(i => i.Id == item.Id);
        _store.SaveDatabase(_db);
        RefreshDashboard();
        ShowToast("Đã xóa thẻ.", true);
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
        DictionaryView.Visibility = tab == "Dictionary" ? Visibility.Visible : Visibility.Collapsed;
        NotesView.Visibility = tab == "Notes" ? Visibility.Visible : Visibility.Collapsed;
        CalendarView.Visibility = tab == "Calendar" ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = tab == "Settings" ? Visibility.Visible : Visibility.Collapsed;

        UIElement activeView = tab switch
        {
            "Import" => ImportView,
            "Arena" or "SmartReview" => ArenaView,
            "Dictionary" => DictionaryView,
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
        _settings.SmtpEmail = SmtpEmailBox.Text.Trim();
        _settings.SmtpAppPassword = SmtpAppPasswordBox.Text.Trim();
        _settings.ResendApiKey = ResendApiKeyBox.Text.Trim();
        _settings.ResendFromEmail = string.IsNullOrWhiteSpace(ResendFromBox.Text) ? "MangJP <onboarding@resend.dev>" : ResendFromBox.Text.Trim();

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
            ApiKeyBox, MongoUriBox, MongoDbNameBox, ReminderIntervalBox,
            GoogleClientIdBox, GoogleClientSecretBox, GoogleCalendarIdBox, GoogleReminderBox,
            StudyLeadMinutesBox, StudyReminderTemplateBox,
            SmtpEmailBox, SmtpAppPasswordBox, ResendApiKeyBox, ResendFromBox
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
        return ApiKeyBox.Text.Trim() != (_settings.GeminiApiKey ?? "")
            || (string.IsNullOrWhiteSpace(ModelComboBox.Text) ? "gemini-3.5-flash-lite" : ModelComboBox.Text.Trim()) != _settings.GeminiModel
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
            || StudyReminderTemplateBox.Text.Trim() != (_settings.StudyTimeReminderTemplate ?? "").Trim()
            || SmtpEmailBox.Text.Trim() != (_settings.SmtpEmail ?? "")
            || SmtpAppPasswordBox.Text.Trim() != (_settings.SmtpAppPassword ?? "")
            || ResendApiKeyBox.Text.Trim() != (_settings.ResendApiKey ?? "")
            || (string.IsNullOrWhiteSpace(ResendFromBox.Text) ? "MangJP <onboarding@resend.dev>" : ResendFromBox.Text.Trim()) != _settings.ResendFromEmail;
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
                var syncedDb = await Task.Run(() => _store.LoadDatabase());
                ReloadAll(syncedDb);
                ShowToast($"{res.Message} ({_store.LastSyncMessage})", true);
                await PromptMongoSyncAfterInstallIfNeededAsync();
            }
            else
            {
                AuthErrorText.Text = res.Message;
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
        OnAuthTabLoginClick(sender, e);
    }

    private async void OnSendResetOtpClick(object sender, RoutedEventArgs e)
    {
        SendOtpBtn.IsEnabled = false;
        ForgotStatusText.Visibility = Visibility.Collapsed;
        string email = ForgotEmailBox.Text;
        var res = await new AuthService(_store).RequestPasswordResetAsync(email);
        SendOtpBtn.IsEnabled = true;
        ForgotStatusText.Text = res.Message;
        ForgotStatusText.Foreground = (Brush)FindResource(res.Success ? "ToastSuccessFg" : "AccentPrimary");
        ForgotStatusText.Visibility = Visibility.Visible;
    }

    private async void OnResetPasswordConfirmClick(object sender, RoutedEventArgs e)
    {
        ResetPwdConfirmBtn.IsEnabled = false;
        string email = ForgotEmailBox.Text;
        string otp = ForgotOtpBox.Text;
        string newPass = ForgotNewPwdBox.Text;
        var res = await Task.Run(() => new AuthService(_store).ResetPasswordWithOtp(email, otp, newPass));
        ResetPwdConfirmBtn.IsEnabled = true;
        ForgotStatusText.Text = res.Message;
        ForgotStatusText.Foreground = (Brush)FindResource(res.Success ? "ToastSuccessFg" : "AccentPrimary");
        ForgotStatusText.Visibility = Visibility.Visible;
        if (res.Success)
        {
            ForgotOtpBox.Text = string.Empty;
            ForgotNewPwdBox.Text = string.Empty;
            OnBackToLoginClick(sender, e);
            ShowToast(res.Message, true);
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
            "☁ Cập nhật dữ liệu MongoDB",
            "Đăng nhập thành công! Bạn có muốn cập nhật dữ liệu với MongoDB không?",
            "Cập nhật ngay");

        if (!confirm)
            return;

        var freshDb = await Task.Run(() => _store.LoadDatabase());
        ReloadAll(freshDb);
        ShowToast(
            _store.IsCloudConnected
                ? $"☁ Đã cập nhật dữ liệu với MongoDB ({_store.LastSyncMessage})"
                : $"⚠ Không thể kết nối MongoDB: {_store.LastSyncMessage}",
            _store.IsCloudConnected);
    }
}
