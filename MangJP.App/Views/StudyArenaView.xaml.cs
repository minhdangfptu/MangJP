using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MangJP.App.Services;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using UserControl = System.Windows.Controls.UserControl;

namespace MangJP.App.Views;

public enum StudyMode
{
    Flashcard,
    MultipleChoice,
    Listening,
    Written,
    Combined,
    Match
}

public partial class StudyArenaView : UserControl
{
    private sealed class ModeSessionState
    {
        public List<StudyItem> Queue { get; set; } = [];
        public List<StudyItem> WrongItems { get; set; } = [];
        public Dictionary<string, bool> Results { get; set; } = new();
        public Dictionary<string, int> CombinedStages { get; set; } = new();
        public int CurrentIndex { get; set; }
        public int CorrectInSession { get; set; }
        public int TotalAttempts { get; set; }
    }

    private sealed class StripSquareRef
    {
        public required Border Border { get; init; }
        public required TextBlock Label { get; init; }
        public required StudyItem Item { get; init; }
    }

    private string _activeSessionKey = string.Empty;
    private readonly Dictionary<StudyMode, ModeSessionState> _modeSessions = new();
    private readonly List<StripSquareRef> _stripRefs = [];

    private List<StudyItem> _originalDeckItems = [];
    private List<StudyItem> _allDeckItems = [];
    private List<StudyItem> _sessionQueue = [];
    private List<StudyItem> _wrongItems = [];
    private readonly Dictionary<string, int> _combinedStages = new(); // 0=MC, 1=Written, 2=Mastered
    private readonly Dictionary<string, bool> _sessionResults = new(); // true=correct/good, false=wrong/again

    private StudyDeck? _currentDeck;
    private StudyMode _mode = StudyMode.Flashcard;
    private bool _isFromSmartReview;
    private List<StudyDeck> _smartDecks = [];
    private List<StudyItem> _smartAllItems = [];
    private int _currentIndex;
    private bool _isFlipped;
    private bool _showFlashcardReading = true;
    private bool _questionAnswered;
    private int _correctInSession;
    private int _totalAttempts;
    private MultipleChoiceQuestion? _currentMc;

    // Match game state
    private readonly Stopwatch _matchStopwatch = new();
    private readonly DispatcherTimer _matchUiTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly DispatcherTimer _autoNextTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private Button? _firstMatchBtn;
    private int _matchPairsRemaining;
    private int _matchCombo;

    public Func<AppSettings>? GetSettings { get; set; }
    public Action<AiTokenUsage>? OnAiUsageRecorded { get; set; }
    public Action<StudyItem>? OnItemUpdated { get; set; }
    public Action<StudyItem, ReviewRating>? OnItemReviewed { get; set; }
    public Action<StudyDeck, double>? OnMatchBestTime { get; set; }
    public Action? OnRequestBackToLibrary { get; set; }
    public Action<string, bool>? ShowToast { get; set; }

    public StudyArenaView()
    {
        InitializeComponent();
        _matchUiTimer.Tick += (_, _) =>
        {
            MatchTimerText.Text = $"{_matchStopwatch.Elapsed.TotalSeconds:F1}s";
        };
        _autoNextTimer.Tick += (_, _) =>
        {
            _autoNextTimer.Stop();
            OnQuizNextClick(this, new RoutedEventArgs());
        };
    }

    private void OnShuffleClick(object sender, RoutedEventArgs e)
    {
        if (_allDeckItems.Count <= 1) return;
        _allDeckItems = _allDeckItems.OrderBy(_ => Random.Shared.Next()).ToList();
        _modeSessions.Clear();
        RestartCurrentMode();
    }

    private void OnResetOrderClick(object sender, RoutedEventArgs e)
    {
        if (_originalDeckItems.Count == 0) return;
        _allDeckItems = _originalDeckItems.ToList();
        _modeSessions.Clear();
        RestartCurrentMode();
        ShowToast?.Invoke("↩ Đã đưa thẻ về thứ tự mặc định!", true);
    }

    public void StartSession(string title, StudyDeck? deck, List<StudyItem> items, StudyMode mode, bool fromSmartReview = false)
    {
        string sessionKey = $"{deck?.Id ?? title}|{items.Count}";
        bool isNewDeck = _activeSessionKey != sessionKey;
        if (isNewDeck)
        {
            _activeSessionKey = sessionKey;
            _modeSessions.Clear();
        }

        _currentDeck = deck;
        _originalDeckItems = items.ToList();
        _allDeckItems = items.ToList();
        _mode = mode;
        _isFromSmartReview = fromSmartReview;
        ArenaDeckTitle.Text = title;

        BackToDeckPickerBtn.Visibility = _isFromSmartReview ? Visibility.Visible : Visibility.Collapsed;
        ModeButtonsPanel.Visibility = Visibility.Visible;
        ProgressBarBorder.Visibility = Visibility.Visible;
        ProgressBadgeBorder.Visibility = Visibility.Visible;
        QuestionStripScroll.Visibility = Visibility.Visible;

        if (!isNewDeck && _modeSessions.ContainsKey(mode))
            RestoreOrStartMode(mode);
        else
            RestartCurrentMode();
        Focus();
    }

    public void ShowSmartReviewDeckPicker(List<StudyDeck> decks, List<StudyItem> allItems)
    {
        _matchStopwatch.Stop();
        _matchUiTimer.Stop();
        _autoNextTimer.Stop();
        SaveCurrentModeSession();

        _smartDecks = decks.ToList();
        _smartAllItems = allItems.ToList();
        _isFromSmartReview = true;

        ArenaDeckTitle.Text = "⚡ Ôn tập thông minh";
        BackToDeckPickerBtn.Visibility = Visibility.Collapsed;
        ModeButtonsPanel.Visibility = Visibility.Collapsed;
        ProgressBarBorder.Visibility = Visibility.Collapsed;
        ProgressBadgeBorder.Visibility = Visibility.Collapsed;
        QuestionStripScroll.Visibility = Visibility.Collapsed;

        var now = DateTime.Now;
        var totalDue = SpacedRepetitionEngine.BuildSmartReviewQueue(_smartAllItems, now);
        var weakItems = StudyAnalyticsService.SelectWeakItems(_smartAllItems, 15);
        QuickWeakStudyBtn.Content = $"🎯 Ôn từ yếu ({weakItems.Count})";
        QuickWeakStudyBtn.Visibility = weakItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ReviewAllDueBtn.Content = $"⚡ Ôn tất cả từ đến hạn ({totalDue.Count})";
        ReviewAllDueBtn.Visibility = totalDue.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DeckPickerSubtitleText.Text = totalDue.Count > 0
            ? $"Hiện có {totalDue.Count} từ đến hạn / chưa nhớ trên {decks.Count} bộ thẻ. Chọn bộ muốn ôn bên dưới:"
            : $"Tuyệt vời! Bạn đã ôn hết từ đến hạn. Bạn vẫn có thể chọn bộ thẻ để ôn lại toàn bộ:";

        RenderSmartReviewDecks(now);
        ShowOnlyPanel(DeckPickerPanel);
    }

    private void OnPickerFilterChanged(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded && DeckPickerPanel.Visibility == Visibility.Visible)
            RenderSmartReviewDecks(DateTime.Now);
    }

    private void OnPickerSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded && DeckPickerPanel.Visibility == Visibility.Visible)
            RenderSmartReviewDecks(DateTime.Now);
    }

    private void RenderSmartReviewDecks(DateTime now)
    {
        ReviewDecksPanel.Children.Clear();

        if (_smartDecks.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = "Chưa có bộ thẻ nào. Hãy vào mục Nhập AI để tạo bộ thẻ mới!",
                FontSize = 13.5,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 40, 0, 0)
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            ReviewDecksPanel.Children.Add(empty);
            return;
        }

        var itemsByDeck = _smartAllItems
            .GroupBy(i => i.DeckId)
            .ToDictionary(g => g.Key, g => g.ToList());

        string query = PickerSearchBox?.Text ?? string.Empty;
        int catFilter = PickerCategoryCombo?.SelectedIndex ?? 0;
        int statusFilter = PickerStatusCombo?.SelectedIndex ?? 0;
        int weekFilter = PickerWeekCombo?.SelectedIndex ?? 0;
        int sortMode = PickerSortCombo?.SelectedIndex ?? 0;

        int diff = (7 + (DateTime.Today.DayOfWeek - DayOfWeek.Monday)) % 7;
        DateTime startOfThisWeek = DateTime.Today.AddDays(-diff);

        var deckEntries = _smartDecks
            .Select(d =>
            {
                var deckItems = itemsByDeck.TryGetValue(d.Id, out var list) ? list : [];
                var dueItems = SpacedRepetitionEngine.BuildSmartReviewQueue(deckItems, now);
                int forgottenCount = deckItems.Count(x => x.IsForgotten);
                int masteredCount = deckItems.Count(x => x.IntervalDays >= 7);
                return (Deck: d, AllItems: deckItems, DueItems: dueItems, ForgottenCount: forgottenCount, MasteredCount: masteredCount);
            })
            .Where(x => string.IsNullOrWhiteSpace(query)
                || VietnameseSearchHelper.MatchesQuery(query, x.Deck.Title, x.Deck.Description));

        if (catFilter is >= 1 and <= 4)
        {
            var targetCat = (DeckCategory)(catFilter - 1);
            deckEntries = deckEntries.Where(x => x.Deck.Category == targetCat);
        }

        deckEntries = statusFilter switch
        {
            1 => deckEntries.Where(x => x.DueItems.Count > 0),
            2 => deckEntries.Where(x => x.ForgottenCount > 0),
            3 => deckEntries.Where(x => x.DueItems.Count == 0),
            _ => deckEntries
        };

        if (weekFilter is 1 or 2)
        {
            DateTime start = weekFilter == 1 ? startOfThisWeek : startOfThisWeek.AddDays(-7);
            DateTime end = weekFilter == 1 ? startOfThisWeek.AddDays(7) : startOfThisWeek;
            deckEntries = deckEntries.Where(x => x.Deck.CreatedAt >= start && x.Deck.CreatedAt < end);
        }

        var orderedDecks = sortMode switch
        {
            1 => deckEntries.OrderByDescending(x => x.Deck.CreatedAt).ToList(),
            2 => deckEntries.OrderBy(x => x.Deck.CreatedAt).ToList(),
            3 => deckEntries.OrderBy(x => x.Deck.Title, StringComparer.CurrentCultureIgnoreCase).ToList(),
            4 => deckEntries.OrderByDescending(x => x.AllItems.Count).ThenByDescending(x => x.DueItems.Count).ToList(),
            _ => deckEntries.OrderByDescending(x => x.DueItems.Count).ThenByDescending(x => x.Deck.CreatedAt).ToList()
        };

        if (orderedDecks.Count == 0)
        {
            var noMatch = new TextBlock
            {
                Text = "Không tìm thấy bộ thẻ nào khớp với bộ lọc hiện tại.",
                FontSize = 13.5,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 36, 0, 0)
            };
            noMatch.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            ReviewDecksPanel.Children.Add(noMatch);
            return;
        }

        foreach (var entry in orderedDecks)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(0.75),
                Padding = new Thickness(18, 14, 18, 14),
                Margin = new Thickness(0, 0, 0, 10)
            };
            card.SetResourceReference(Border.BorderBrushProperty, "BorderDivider");
            card.SetResourceReference(Border.BackgroundProperty, "BgCard");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            var titleRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var titleBlock = new TextBlock
            {
                Text = entry.Deck.Title,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            titleRow.Children.Add(titleBlock);

            var catBadge = new Border
            {
                CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(0.75),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            catBadge.SetResourceReference(Border.BackgroundProperty, "BgGhost");
            catBadge.SetResourceReference(Border.BorderBrushProperty, "BorderDivider");
            var catText = new TextBlock
            {
                Text = entry.Deck.Category.ToDisplayName(),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold
            };
            catText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            catBadge.Child = catText;
            titleRow.Children.Add(catBadge);

            var badge = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.SetResourceReference(Border.BackgroundProperty, entry.DueItems.Count > 0 ? "AccentSoftBg" : "SuccessBg");
            var badgeText = new TextBlock
            {
                Text = entry.DueItems.Count > 0 ? $"{entry.DueItems.Count} cần ôn" : "✓ Đã xong",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold
            };
            badgeText.SetResourceReference(TextBlock.ForegroundProperty, entry.DueItems.Count > 0 ? "AccentSoftFg" : "SuccessFg");
            badge.Child = badgeText;
            titleRow.Children.Add(badge);

            infoStack.Children.Add(titleRow);

            var metaBlock = new TextBlock
            {
                Text = $"{entry.AllItems.Count} thẻ · {entry.MasteredCount} đã thuộc · Ngày tạo {entry.Deck.CreatedAt:dd/MM/yyyy}",
                FontSize = 12,
                Margin = new Thickness(0, 4, 0, 0)
            };
            metaBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            infoStack.Children.Add(metaBlock);

            DateTime? lastReviewed = entry.AllItems.Count > 0 ? entry.AllItems.Max(i => i.LastReviewedAt) : null;
            var lastReviewBlock = new TextBlock
            {
                Text = lastReviewed is DateTime lr
                    ? $"🕒 Lần ôn gần nhất: {lr:dd/MM/yyyy HH:mm}"
                    : "🕒 Lần ôn gần nhất: Chưa ôn lần nào",
                FontSize = 11.5,
                Margin = new Thickness(0, 3, 0, 0)
            };
            lastReviewBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            infoStack.Children.Add(lastReviewBlock);

            Grid.SetColumn(infoStack, 0);
            grid.Children.Add(infoStack);

            var actionStack = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };

            if (entry.DueItems.Count > 0)
            {
                var dueBtn = new Button
                {
                    Content = $"⚡ Ôn đến hạn ({entry.DueItems.Count})",
                    Style = (Style)FindResource("PrimaryButtonStyle"),
                    Padding = new Thickness(14, 7, 14, 7),
                    Margin = new Thickness(0, 0, 8, 0)
                };
                dueBtn.Click += (_, _) =>
                    StartSession($"⚡ {entry.Deck.Title} (Đến hạn)", entry.Deck, entry.DueItems, StudyMode.Flashcard, fromSmartReview: true);
                actionStack.Children.Add(dueBtn);
            }

            var allBtn = new Button
            {
                Content = $"📖 Ôn cả bộ ({entry.AllItems.Count})",
                Style = (Style)FindResource("MiniActionButtonStyle"),
                Padding = new Thickness(12, 7, 12, 7),
                IsEnabled = entry.AllItems.Count > 0
            };
            allBtn.Click += (_, _) =>
                StartSession($"📖 {entry.Deck.Title}", entry.Deck, entry.AllItems, StudyMode.Flashcard, fromSmartReview: true);
            actionStack.Children.Add(allBtn);

            Grid.SetColumn(actionStack, 1);
            grid.Children.Add(actionStack);

            card.Child = grid;
            ReviewDecksPanel.Children.Add(card);
        }
    }

    private void OnQuickWeakStudyClick(object sender, RoutedEventArgs e)
    {
        var weak = StudyAnalyticsService.SelectWeakItems(_smartAllItems, 15);
        if (weak.Count == 0)
        {
            ShowToast?.Invoke("Chưa có từ nào để ôn nhanh.", false);
            return;
        }
        StartSession($"🎯 Ôn nhanh {weak.Count} từ yếu", null, weak, StudyMode.MultipleChoice, fromSmartReview: true);
    }

    private void OnReviewAllDueClick(object sender, RoutedEventArgs e)
    {
        var dueQueue = SpacedRepetitionEngine.BuildSmartReviewQueue(_smartAllItems, DateTime.Now);
        if (dueQueue.Count == 0)
        {
            ShowToast?.Invoke("Tuyệt vời! Bạn không có từ nào cần ôn lúc này.", true);
            return;
        }
        StartSession("⚡ Ôn tất cả từ đến hạn", null, dueQueue, StudyMode.Flashcard, fromSmartReview: true);
    }

    private void OnBackToDeckPickerClick(object sender, RoutedEventArgs e)
    {
        ShowSmartReviewDeckPicker(_smartDecks, _smartAllItems);
    }

    private void RestartCurrentMode()
    {
        _matchStopwatch.Stop();
        _matchUiTimer.Stop();
        _autoNextTimer.Stop();
        SaveCurrentModeSession();

        UpdateModeButtons();

        if (_allDeckItems.Count == 0)
        {
            ShowOnlyPanel(EmptyStatePanel);
            ProgressBadgeText.Text = "0 / 0";
            ProgressFill.Width = 0;
            return;
        }

        _wrongItems.Clear();
        _sessionResults.Clear();
        _correctInSession = 0;
        _totalAttempts = 0;
        _currentIndex = 0;

        if (_mode == StudyMode.Match)
        {
            QuestionStripScroll.Visibility = Visibility.Collapsed;
            StartMatchGame();
            return;
        }

        QuestionStripScroll.Visibility = Visibility.Visible;

        _sessionQueue = _allDeckItems.ToList();
        if (_mode == StudyMode.Combined)
        {
            _combinedStages.Clear();
            foreach (var item in _sessionQueue)
                _combinedStages[item.Id] = 0;
        }

        LoadCurrentCard();
    }

    private void UpdateModeButtons()
    {
        Button[] buttons = [ModeFlashcardBtn, ModeMcBtn, ModeListeningBtn, ModeWrittenBtn, ModeCombinedBtn, ModeMatchBtn];
        foreach (var btn in buttons)
        {
            bool active = btn.Tag?.ToString() == _mode.ToString();
            btn.SetResourceReference(BorderBrushProperty, active ? "AccentPrimary" : "BorderSubtle");
            btn.SetResourceReference(BackgroundProperty, active ? "AccentSoftBg" : "BgGhost");
            btn.SetResourceReference(ForegroundProperty, active ? "AccentSoftFg" : "TextPrimary");
        }
    }

    private void ShowOnlyPanel(UIElement target)
    {
        DeckPickerPanel.Visibility = Visibility.Collapsed;
        EmptyStatePanel.Visibility = Visibility.Collapsed;
        FlashcardPanel.Visibility = Visibility.Collapsed;
        McPanel.Visibility = Visibility.Collapsed;
        WrittenPanel.Visibility = Visibility.Collapsed;
        MatchPanel.Visibility = Visibility.Collapsed;
        SummaryPanel.Visibility = Visibility.Collapsed;
        target.Visibility = Visibility.Visible;
        UiAnimations.AnimateViewEntrance(target);
    }

    private void UpdateProgress(int done, int total)
    {
        ProgressBadgeText.Text = $"{done} / {total}";
        double ratio = total <= 0 ? 0 : Math.Clamp((double)done / total, 0, 1);
        double maxWidth = ProgressBarBorder.ActualWidth > 0
            ? ProgressBarBorder.ActualWidth
            : Math.Max(ActualWidth - 40, 200);
        UiAnimations.AnimateWidth(ProgressFill, maxWidth * ratio);
    }

    private StudyItem? CurrentItem =>
        _currentIndex >= 0 && _currentIndex < _sessionQueue.Count
            ? _sessionQueue[_currentIndex]
            : null;

    private void LoadCurrentCard()
    {
        _autoNextTimer.Stop();
        if (_mode == StudyMode.Combined)
        {
            var remaining = _sessionQueue.Where(x => _combinedStages.GetValueOrDefault(x.Id) < 2).ToList();
            int mastered = _sessionQueue.Count - remaining.Count;
            UpdateProgress(mastered, _sessionQueue.Count);

            if (remaining.Count == 0)
            {
                ShowSummary();
                return;
            }

            // Pick requested index if still valid, otherwise next non-mastered item
            if (_currentIndex < 0 || _currentIndex >= _sessionQueue.Count || _combinedStages.GetValueOrDefault(_sessionQueue[_currentIndex].Id) >= 2)
                _currentIndex = _sessionQueue.IndexOf(remaining[0]);

            UpdateNavButtonsState();
            var item = _sessionQueue[_currentIndex];
            int stage = _combinedStages[item.Id];
            if (stage == 0)
                ShowMultipleChoiceFor(item, "Kết hợp · Bước 1/2: Chọn nghĩa đúng");
            else
                ShowWrittenFor(item, "Kết hợp · Bước 2/2: Tự điền tiếng Nhật");
            return;
        }

        if (_currentIndex >= _sessionQueue.Count)
        {
            UpdateProgress(_sessionQueue.Count, _sessionQueue.Count);
            ShowSummary();
            return;
        }

        UpdateProgress(_currentIndex, _sessionQueue.Count);
        UpdateNavButtonsState();
        var current = _sessionQueue[_currentIndex];

        switch (_mode)
        {
            case StudyMode.Flashcard:
                FcPrevBtn.IsEnabled = _currentIndex > 0;
                ShowFlashcardFor(current);
                break;
            case StudyMode.MultipleChoice:
                ShowMultipleChoiceFor(current, "Trắc nghiệm · Chọn nghĩa tiếng Việt đúng", listeningMode: false);
                break;
            case StudyMode.Listening:
                ShowMultipleChoiceFor(current, "Nghe hiểu · Nghe phát âm và chọn nghĩa đúng", listeningMode: true);
                break;
            case StudyMode.Written:
                ShowWrittenFor(current, "Điền từ · Nhập từ tiếng Nhật hoặc Hiragana");
                break;
        }
    }

    // ==================== 1. FLASHCARD ====================
    private void ShowFlashcardFor(StudyItem item)
    {
        ShowOnlyPanel(FlashcardPanel);
        _isFlipped = false;
        FcBackDetails.Visibility = Visibility.Collapsed;
        FcFlipHint.Visibility = Visibility.Visible;

        FcTypeBadge.Text = item.Type switch
        {
            StudyItemType.Grammar => "Ngữ pháp",
            StudyItemType.Note => "Ghi chú",
            _ => "Từ vựng"
        };

        FcTermText.Text = item.Term;
        bool hasReading = !string.IsNullOrWhiteSpace(item.Reading) && item.Reading != item.Term;
        FcReadingText.Text = hasReading ? item.Reading : string.Empty;
        FcReadingText.Visibility = hasReading && _showFlashcardReading ? Visibility.Visible : Visibility.Collapsed;
        FcReadingToggleBtn.Visibility = hasReading ? Visibility.Visible : Visibility.Collapsed;
        FcReadingToggleBtn.Content = _showFlashcardReading ? "あ Ẩn đọc (R)" : "あ Hiện đọc (R)";
        FcMeaningText.Text = item.Meaning;
        FcExampleJpText.Text = item.ExampleJp;
        FcExampleViText.Text = item.ExampleVi;
        FcNoteText.Text = string.IsNullOrWhiteSpace(item.Note) ? string.Empty : $"💡 {item.Note}";
        ApplyFlashcardImage(item.ImageUrl);

        RateAgainHint.Text = SpacedRepetitionEngine.PreviewNextIntervalLabel(item, ReviewRating.Again);
        RateHardHint.Text = SpacedRepetitionEngine.PreviewNextIntervalLabel(item, ReviewRating.Hard);
        RateGoodHint.Text = SpacedRepetitionEngine.PreviewNextIntervalLabel(item, ReviewRating.Good);
        RateEasyHint.Text = SpacedRepetitionEngine.PreviewNextIntervalLabel(item, ReviewRating.Easy);
    }

    private void ApplyFlashcardImage(string? imageUrl)
    {
        var bmp = WordImagePickerDialog.TryLoadBitmap(imageUrl);
        if (bmp != null)
        {
            FcImage.Source = bmp;
            FcImageBorder.Visibility = Visibility.Visible;
            FcImageBtn.Content = "🖼 Đổi ảnh";
        }
        else
        {
            FcImage.Source = null;
            FcImageBorder.Visibility = Visibility.Collapsed;
            FcImageBtn.Content = "🖼 Ảnh";
        }
    }

    private void OnPickFlashcardImageClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        var item = CurrentItem;
        if (item == null) return;

        var settings = GetSettings?.Invoke() ?? new AppSettings();
        var dlg = new WordImagePickerDialog(Window.GetWindow(this), settings, item, OnAiUsageRecorded);
        if (dlg.ShowDialog() == true && dlg.DidChange)
        {
            item.ImageUrl = dlg.SelectedImageUrl;
            ApplyFlashcardImage(item.ImageUrl);
            OnItemUpdated?.Invoke(item);
            ShowToast?.Invoke(string.IsNullOrWhiteSpace(item.ImageUrl) ? "Đã gỡ ảnh khỏi thẻ." : "✅ Đã gắn ảnh minh hoạ vào thẻ!", true);
        }
    }

    private void OnToggleFlashcardReadingClick(object sender, RoutedEventArgs e)
    {
        _showFlashcardReading = !_showFlashcardReading;
        if (CurrentItem != null && _mode == StudyMode.Flashcard)
        {
            bool hasReading = !string.IsNullOrWhiteSpace(CurrentItem.Reading) && CurrentItem.Reading != CurrentItem.Term;
            FcReadingText.Visibility = hasReading && _showFlashcardReading ? Visibility.Visible : Visibility.Collapsed;
            FcReadingToggleBtn.Content = _showFlashcardReading ? "あ Ẩn đọc (R)" : "あ Hiện đọc (R)";
        }
        if (_currentMc != null && (_mode == StudyMode.MultipleChoice || _mode == StudyMode.Combined || _mode == StudyMode.Listening))
        {
            bool hasSub = !string.IsNullOrWhiteSpace(_currentMc.SubPrompt);
            bool promptVisible = McPromptText.Visibility == Visibility.Visible;
            McSubPromptText.Visibility = hasSub && promptVisible && _showFlashcardReading ? Visibility.Visible : Visibility.Collapsed;
            McReadingToggleBtn.Content = _showFlashcardReading ? "あ Ẩn đọc (R)" : "あ Hiện đọc (R)";
        }
    }

    private void OnFlashcardClick(object sender, MouseButtonEventArgs e) => FlipFlashcard();

    private void FlipFlashcard()
    {
        if (_mode != StudyMode.Flashcard || CurrentItem == null) return;
        _isFlipped = !_isFlipped;
        UiAnimations.AnimateFlip(FlashcardBorder, () =>
        {
            FcBackDetails.Visibility = _isFlipped ? Visibility.Visible : Visibility.Collapsed;
            FcFlipHint.Visibility = _isFlipped ? Visibility.Collapsed : Visibility.Visible;
        });
    }

    private void OnFlashcardRateClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && Enum.TryParse<ReviewRating>(tag, out var rating))
            RateCurrentFlashcard(rating);
    }

    private void RateCurrentFlashcard(ReviewRating rating)
    {
        var item = CurrentItem;
        if (item == null) return;

        _totalAttempts++;
        bool passed = rating != ReviewRating.Again;
        _sessionResults[item.Id] = passed;
        if (!passed)
        {
            if (!_wrongItems.Contains(item)) _wrongItems.Add(item);
        }
        else
        {
            _correctInSession++;
        }

        OnItemReviewed?.Invoke(item, rating);
        _currentIndex++;
        LoadCurrentCard();
    }

    // ==================== 2. MULTIPLE CHOICE & LISTENING ====================
    private void ShowMultipleChoiceFor(StudyItem item, string stageLabel, bool listeningMode = false)
    {
        ShowOnlyPanel(McPanel);
        _questionAnswered = false;
        McFeedbackBox.Visibility = Visibility.Collapsed;
        McStageLabel.Text = stageLabel;

        _currentMc = QuizEngine.BuildMultipleChoice(item, _allDeckItems);
        McPromptText.Text = _currentMc.Prompt;
        McSubPromptText.Text = _currentMc.SubPrompt;

        if (listeningMode)
        {
            McPromptText.Visibility = Visibility.Collapsed;
            McSubPromptText.Visibility = Visibility.Collapsed;
            McBigListenBtn.Visibility = Visibility.Visible;
            McListeningHintBtn.Visibility = Visibility.Visible;
            McReadingToggleBtn.Visibility = Visibility.Collapsed;
            JapaneseTtsService.SpeakAsync(JapaneseTtsService.GetSpeakableText(item.Term, item.Reading));
        }
        else
        {
            bool hasSub = !string.IsNullOrWhiteSpace(_currentMc.SubPrompt);
            McPromptText.Visibility = Visibility.Visible;
            McSubPromptText.Visibility = hasSub && _showFlashcardReading ? Visibility.Visible : Visibility.Collapsed;
            McBigListenBtn.Visibility = Visibility.Collapsed;
            McListeningHintBtn.Visibility = Visibility.Collapsed;
            McReadingToggleBtn.Visibility = hasSub ? Visibility.Visible : Visibility.Collapsed;
            McReadingToggleBtn.Content = _showFlashcardReading ? "あ Ẩn đọc (R)" : "あ Hiện đọc (R)";
        }

        Button[] opts = [McOpt0, McOpt1, McOpt2, McOpt3];
        for (int i = 0; i < 4; i++)
        {
            opts[i].Content = _currentMc.Options[i];
            opts[i].IsEnabled = true;
            opts[i].FontWeight = FontWeights.Normal;
            opts[i].BorderThickness = new Thickness(0.75);
            opts[i].SetResourceReference(BackgroundProperty, "BgGhost");
            opts[i].SetResourceReference(BorderBrushProperty, "BorderSubtle");
            opts[i].SetResourceReference(ForegroundProperty, "TextPrimary");
        }
    }

    private void OnListeningHintClick(object sender, RoutedEventArgs e)
    {
        if (_currentMc == null) return;
        McPromptText.Visibility = Visibility.Visible;
        McSubPromptText.Visibility = string.IsNullOrWhiteSpace(_currentMc.SubPrompt) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnMcOptionClick(object sender, RoutedEventArgs e)
    {
        if (_questionAnswered || _currentMc == null) return;
        if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out int chosen))
            SubmitMcChoice(chosen);
    }

    private void SubmitMcChoice(int chosenIndex)
    {
        if (_questionAnswered || _currentMc == null) return;
        _questionAnswered = true;
        _totalAttempts++;

        Button[] opts = [McOpt0, McOpt1, McOpt2, McOpt3];
        bool isCorrect = chosenIndex == _currentMc.CorrectIndex;

        var greenBorder = new SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 185, 129));
        greenBorder.Freeze();

        // Update UI feedback IMMEDIATELY before saving/syncing
        opts[_currentMc.CorrectIndex].SetResourceReference(BackgroundProperty, "ToastSuccessBg");
        opts[_currentMc.CorrectIndex].SetResourceReference(ForegroundProperty, "ToastSuccessFg");
        opts[_currentMc.CorrectIndex].BorderBrush = greenBorder;
        opts[_currentMc.CorrectIndex].BorderThickness = new Thickness(1.5);
        opts[_currentMc.CorrectIndex].FontWeight = FontWeights.Bold;

        if (!isCorrect)
        {
            opts[chosenIndex].SetResourceReference(BackgroundProperty, "ToastErrorBg");
            opts[chosenIndex].SetResourceReference(BorderBrushProperty, "DangerFg");
            opts[chosenIndex].SetResourceReference(ForegroundProperty, "ToastErrorFg");
            opts[chosenIndex].BorderThickness = new Thickness(1.5);
            if (!_wrongItems.Contains(_currentMc.Item)) _wrongItems.Add(_currentMc.Item);

            if (_mode == StudyMode.Combined)
            {
                _combinedStages[_currentMc.Item.Id] = 0;
                _sessionQueue.Remove(_currentMc.Item);
                _sessionQueue.Add(_currentMc.Item);
            }
            _sessionResults[_currentMc.Item.Id] = false;
        }
        else
        {
            _correctInSession++;
            if (_mode == StudyMode.Combined)
            {
                _combinedStages[_currentMc.Item.Id] = 1;
                _sessionQueue.Remove(_currentMc.Item);
                _sessionQueue.Add(_currentMc.Item);
                _sessionResults[_currentMc.Item.Id] = true;
            }
            else
            {
                _sessionResults[_currentMc.Item.Id] = true;
            }
        }

        RenderQuestionStrip();

        if (_mode == StudyMode.Listening)
        {
            McPromptText.Visibility = Visibility.Visible;
            McSubPromptText.Visibility = string.IsNullOrWhiteSpace(_currentMc.SubPrompt) ? Visibility.Collapsed : Visibility.Visible;
            McListeningHintBtn.Visibility = Visibility.Collapsed;
        }

        McFeedbackBox.Visibility = Visibility.Visible;
        McFeedbackBox.SetResourceReference(Border.BackgroundProperty, isCorrect ? "SuccessBg" : "DangerBg");
        McFeedbackBox.SetResourceReference(Border.BorderBrushProperty, isCorrect ? "SuccessFg" : "DangerFg");
        McFeedbackTitle.Text = isCorrect ? "✓ Chính xác! (tự chuyển sau 1s)" : $"✕ Chưa đúng — Đáp án: {_currentMc.Options[_currentMc.CorrectIndex]}";
        McFeedbackTitle.SetResourceReference(TextBlock.ForegroundProperty, isCorrect ? "SuccessFg" : "DangerFg");
        string mcDetail = string.IsNullOrWhiteSpace(_currentMc.Item.ExampleJp)
            ? (_currentMc.Item.Note ?? string.Empty)
            : $"{_currentMc.Item.ExampleJp} ({_currentMc.Item.ExampleVi})";
        McFeedbackDetail.Text = mcDetail;
        McFeedbackDetail.Visibility = string.IsNullOrWhiteSpace(mcDetail) ? Visibility.Collapsed : Visibility.Visible;

        OnItemReviewed?.Invoke(_currentMc.Item, isCorrect ? ReviewRating.Good : ReviewRating.Again);
        SaveCurrentModeSession();

        if (isCorrect)
        {
            _autoNextTimer.Stop();
            _autoNextTimer.Start();
        }
    }

    // ==================== 3. WRITTEN / FILL-IN ====================
    private void ShowWrittenFor(StudyItem item, string stageLabel)
    {
        ShowOnlyPanel(WrittenPanel);
        _questionAnswered = false;
        WrittenFeedbackBox.Visibility = Visibility.Collapsed;
        WrittenStageLabel.Text = stageLabel;
        WrittenPromptText.Text = item.Meaning;
        WrittenHintText.Text = string.Empty;
        WrittenInputBox.Text = string.Empty;
        WrittenInputBox.IsEnabled = true;
        WrittenCheckBtn.IsEnabled = true;
        WrittenInputBox.Focus();
    }

    private void OnWrittenHintClick(object sender, RoutedEventArgs e)
    {
        var item = CurrentItem;
        if (item == null) return;
        string target = string.IsNullOrWhiteSpace(item.Reading) ? item.Term : item.Reading;
        if (target.Length > 0)
            WrittenHintText.Text = $"💡 Gợi ý: Bắt đầu bằng '{target[0]}' ({target.Length} ký tự)";
    }

    private void OnWrittenInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (!_questionAnswered)
                CheckWrittenAnswer();
            else
                OnQuizNextClick(this, new RoutedEventArgs());
        }
    }

    private void OnWrittenCheckClick(object sender, RoutedEventArgs e) => CheckWrittenAnswer();

    private void CheckWrittenAnswer()
    {
        var item = CurrentItem;
        if (item == null || _questionAnswered) return;

        _questionAnswered = true;
        _totalAttempts++;
        WrittenInputBox.IsEnabled = false;
        WrittenCheckBtn.IsEnabled = false;

        bool isCorrect = QuizEngine.CheckWrittenAnswer(item, WrittenInputBox.Text, promptIsMeaning: true);
        if (isCorrect)
        {
            _correctInSession++;
            _sessionResults[item.Id] = true;
            OnItemReviewed?.Invoke(item, ReviewRating.Good);
            if (_mode == StudyMode.Combined)
                _combinedStages[item.Id] = 2;
        }
        else
        {
            _sessionResults[item.Id] = false;
            if (!_wrongItems.Contains(item)) _wrongItems.Add(item);
            OnItemReviewed?.Invoke(item, ReviewRating.Again);
            if (_mode == StudyMode.Combined)
            {
                _combinedStages[item.Id] = 0;
                _sessionQueue.Remove(item);
                _sessionQueue.Add(item);
            }
        }

        RenderQuestionStrip();
        SaveCurrentModeSession();
        WrittenFeedbackBox.Visibility = Visibility.Visible;
        WrittenFeedbackBox.SetResourceReference(Border.BackgroundProperty, isCorrect ? "SuccessBg" : "DangerBg");
        WrittenFeedbackBox.SetResourceReference(Border.BorderBrushProperty, isCorrect ? "SuccessFg" : "DangerFg");
        string expected = string.IsNullOrWhiteSpace(item.Reading) || item.Reading == item.Term
            ? item.Term
            : $"{item.Term} ({item.Reading})";
        WrittenFeedbackTitle.Text = isCorrect ? $"✓ Chuẩn xác! {expected} (tự chuyển sau 1s)" : $"✕ Đáp án đúng: {expected}";
        WrittenFeedbackTitle.SetResourceReference(TextBlock.ForegroundProperty, isCorrect ? "SuccessFg" : "DangerFg");
        WrittenFeedbackDetail.Visibility = string.IsNullOrWhiteSpace(WrittenFeedbackDetail.Text) ? Visibility.Collapsed : Visibility.Visible;
        WrittenFeedbackDetail.Text = item.ExampleJp;

        if (isCorrect)
        {
            _autoNextTimer.Stop();
            _autoNextTimer.Start();
        }
    }

    private void OnQuizNextClick(object sender, RoutedEventArgs e)
    {
        _autoNextTimer.Stop();
        if (_mode != StudyMode.Combined)
            _currentIndex++;
        LoadCurrentCard();
    }

    // ==================== 4. MATCH GAME ====================
    private void StartMatchGame()
    {
        ShowOnlyPanel(MatchPanel);
        MatchGrid.Children.Clear();
        _firstMatchBtn = null;
        _matchCombo = 0;
        MatchComboText.Text = "0";
        MatchBestText.Text = _currentDeck?.BestMatchSeconds is double best
            ? $"🏆 Kỷ lục: {best:F1}s"
            : "🏆 Kỷ lục: --";

        var pairs = _allDeckItems.OrderBy(_ => Random.Shared.Next()).Take(6).ToList();
        _matchPairsRemaining = pairs.Count;
        UpdateProgress(0, pairs.Count);

        var tiles = new List<(string PairId, string Label, bool IsJp)>();
        foreach (var p in pairs)
        {
            string jp = string.IsNullOrWhiteSpace(p.Reading) || p.Reading == p.Term
                ? p.Term
                : $"{p.Term}\n({p.Reading})";
            tiles.Add((p.Id, jp, true));
            tiles.Add((p.Id, p.Meaning, false));
        }

        foreach (var tile in tiles.OrderBy(_ => Random.Shared.Next()))
        {
            int len = tile.Label.Length;
            double fontSize = tile.IsJp
                ? (len <= 6 ? 24 : len <= 14 ? 19 : 16)
                : (len <= 8 ? 22 : len <= 20 ? 18 : 15.5);

            var btn = new Button
            {
                Content = new TextBlock
                {
                    Text = tile.Label,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    FontSize = fontSize,
                    FontWeight = tile.IsJp ? FontWeights.Bold : FontWeights.SemiBold,
                    FontFamily = new System.Windows.Media.FontFamily("Yu Gothic UI, Segoe UI")
                },
                Style = (Style)FindResource("GhostButtonStyle"),
                Margin = new Thickness(7),
                Padding = new Thickness(14),
                Tag = tile.PairId
            };
            btn.Click += OnMatchTileClick;
            MatchGrid.Children.Add(btn);
        }

        _matchStopwatch.Restart();
        _matchUiTimer.Start();
    }

    private async void OnMatchTileClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button clicked || !clicked.IsEnabled)
            return;

        if (_firstMatchBtn == null)
        {
            _firstMatchBtn = clicked;
            clicked.BorderBrush = (Brush)FindResource("AccentPrimary");
            clicked.Background = (Brush)FindResource("AccentSoftBg");
            return;
        }

        if (_firstMatchBtn == clicked)
        {
            clicked.BorderBrush = (Brush)FindResource("BorderSubtle");
            clicked.Background = (Brush)FindResource("BgGhost");
            _firstMatchBtn = null;
            return;
        }

        var first = _firstMatchBtn;
        _firstMatchBtn = null;

        bool matched = Equals(first.Tag, clicked.Tag);
        if (matched)
        {
            UiAnimations.AnimatePop(first);
            UiAnimations.AnimatePop(clicked);
            first.IsEnabled = false;
            clicked.IsEnabled = false;
            first.Opacity = 0.25;
            clicked.Opacity = 0.25;
            _matchCombo++;
            MatchComboText.Text = _matchCombo.ToString();
            _matchPairsRemaining--;

            int totalPairs = MatchGrid.Children.Count / 2;
            UpdateProgress(totalPairs - _matchPairsRemaining, totalPairs);

            if (_matchPairsRemaining <= 0)
            {
                _matchStopwatch.Stop();
                _matchUiTimer.Stop();
                double elapsed = _matchStopwatch.Elapsed.TotalSeconds;
                if (_currentDeck != null && (_currentDeck.BestMatchSeconds == null || elapsed < _currentDeck.BestMatchSeconds))
                {
                    OnMatchBestTime?.Invoke(_currentDeck, elapsed);
                    MatchBestText.Text = $"🏆 Kỷ lục mới: {elapsed:F1}s!";
                }
                ShowToast?.Invoke($"🎮 Hoàn thành Ghép thẻ trong {elapsed:F1} giây!", true);
            }
        }
        else
        {
            _matchCombo = 0;
            MatchComboText.Text = "0";
            first.Background = (Brush)FindResource("ToastErrorBg");
            clicked.Background = (Brush)FindResource("ToastErrorBg");
            UiAnimations.AnimateShake(first);
            UiAnimations.AnimateShake(clicked);
            await Task.Delay(320);
            first.Background = (Brush)FindResource("BgGhost");
            first.BorderBrush = (Brush)FindResource("BorderSubtle");
            clicked.Background = (Brush)FindResource("BgGhost");
            clicked.BorderBrush = (Brush)FindResource("BorderSubtle");
        }
    }

    private void OnRestartMatchClick(object sender, RoutedEventArgs e) => StartMatchGame();

    // ==================== SUMMARY & NAVIGATION ====================
    private void ShowSummary()
    {
        ShowOnlyPanel(SummaryPanel);
        int accuracy = _totalAttempts > 0 ? (int)Math.Round(_correctInSession * 100.0 / _totalAttempts) : 100;
        SummaryStatsText.Text = $"Độ chính xác: {accuracy}% ({_correctInSession}/{_totalAttempts})\nSố từ cần ôn lại: {_wrongItems.Count}";
        RetryWrongBtn.Visibility = _wrongItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnRetryWrongClick(object sender, RoutedEventArgs e)
    {
        if (_wrongItems.Count == 0) return;
        _allDeckItems = _wrongItems.ToList();
        RestartCurrentMode();
    }

    private void OnBackToLibraryClick(object sender, RoutedEventArgs e) => OnRequestBackToLibrary?.Invoke();

    public void PauseActiveSession()
    {
        _autoNextTimer.Stop();
        _matchStopwatch.Stop();
        _matchUiTimer.Stop();
        SaveCurrentModeSession();
    }

    private void SaveCurrentModeSession()
    {
        if (_mode == StudyMode.Match || _sessionQueue.Count == 0) return;
        _modeSessions[_mode] = new ModeSessionState
        {
            Queue = _sessionQueue.ToList(),
            WrongItems = _wrongItems.ToList(),
            Results = new Dictionary<string, bool>(_sessionResults),
            CombinedStages = new Dictionary<string, int>(_combinedStages),
            CurrentIndex = _currentIndex,
            CorrectInSession = _correctInSession,
            TotalAttempts = _totalAttempts
        };
    }

    private void RestoreOrStartMode(StudyMode targetMode)
    {
        _autoNextTimer.Stop();
        _matchStopwatch.Stop();
        _matchUiTimer.Stop();
        _autoNextTimer.Stop();
        SaveCurrentModeSession();

        _mode = targetMode;
        UpdateModeButtons();

        if (targetMode == StudyMode.Match)
        {
            QuestionStripScroll.Visibility = Visibility.Collapsed;
            StartMatchGame();
            return;
        }

        if (_modeSessions.TryGetValue(targetMode, out var saved) && saved.Queue.Count > 0)
        {
            QuestionStripScroll.Visibility = Visibility.Visible;
            _sessionQueue = saved.Queue.ToList();
            _wrongItems = saved.WrongItems.ToList();
            _sessionResults.Clear();
            foreach (var kv in saved.Results) _sessionResults[kv.Key] = kv.Value;
            _combinedStages.Clear();
            foreach (var kv in saved.CombinedStages) _combinedStages[kv.Key] = kv.Value;
            _currentIndex = Math.Clamp(saved.CurrentIndex, 0, _sessionQueue.Count);
            _correctInSession = saved.CorrectInSession;
            _totalAttempts = saved.TotalAttempts;

            RebuildQuestionStrip();
            LoadCurrentCard();
            return;
        }

        RestartCurrentMode();
    }

    private void OnModeSwitchClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && Enum.TryParse<StudyMode>(tag, out var newMode))
        {
            if (newMode == _mode) return;
            SaveCurrentModeSession();
            RestoreOrStartMode(newMode);
        }
    }

    private void OnSpeakCurrentClick(object sender, RoutedEventArgs e)
    {
        if (CurrentItem != null)
            JapaneseTtsService.SpeakAsync(JapaneseTtsService.GetSpeakableText(CurrentItem.Term, CurrentItem.Reading));
    }

    private void UpdateNavButtonsState()
    {
        bool canPrev = _currentIndex > 0;
        FcPrevBtn.IsEnabled = canPrev;
        McPrevBtn.IsEnabled = canPrev;
        WrittenPrevBtn.IsEnabled = canPrev;
        RenderQuestionStrip();
    }

    private void OnPrevItemClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        MoveSessionItem(-1);
    }

    private void OnNextItemClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        MoveSessionItem(1);
    }

    private void RebuildQuestionStrip()
    {
        QuestionNumbersStrip.Children.Clear();
        _stripRefs.Clear();

        for (int i = 0; i < _sessionQueue.Count; i++)
        {
            int idx = i;
            var item = _sessionQueue[i];

            var label = new TextBlock
            {
                Text = (i + 1).ToString(),
                FontSize = 11.5,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var bd = new Border
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(0, 0, 5, 5),
                CornerRadius = new CornerRadius(7),
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = label,
                ToolTip = $"{i + 1}. {item.Term}" + (string.IsNullOrWhiteSpace(item.Reading) || item.Reading == item.Term ? "" : $" ({item.Reading})")
            };

            bd.MouseLeftButtonUp += (_, ev) =>
            {
                ev.Handled = true;
                _currentIndex = idx;
                LoadCurrentCard();
                Focus();
            };

            _stripRefs.Add(new StripSquareRef { Border = bd, Label = label, Item = item });
            QuestionNumbersStrip.Children.Add(bd);
        }

        UpdateQuestionStripStyles();
    }

    private void UpdateQuestionStripStyles()
    {
        for (int i = 0; i < _stripRefs.Count; i++)
        {
            var r = _stripRefs[i];
            bool isCurrent = i == _currentIndex;
            bool isDoneCombined = _mode == StudyMode.Combined && _combinedStages.GetValueOrDefault(r.Item.Id) >= 2;
            bool hasResult = _sessionResults.TryGetValue(r.Item.Id, out bool isCorrectResult);
            bool isGreen = isDoneCombined || (hasResult && isCorrectResult);
            bool isRed = !isDoneCombined && hasResult && !isCorrectResult;

            string bgKey = isGreen ? "SuccessBg" : (isRed ? "DangerBg" : "BgGhost");
            string fgKey = isGreen ? "SuccessFg" : (isRed ? "DangerFg" : "TextPrimary");
            string borderKey = isCurrent ? "TextPrimary" : (isGreen ? "SuccessFg" : (isRed ? "DangerFg" : "BorderDivider"));

            r.Border.BorderThickness = new Thickness(isCurrent ? 2 : 0.75);
            r.Border.SetResourceReference(Border.BackgroundProperty, bgKey);
            r.Border.SetResourceReference(Border.BorderBrushProperty, borderKey);
            r.Label.FontWeight = isCurrent ? FontWeights.Bold : FontWeights.SemiBold;
            r.Label.SetResourceReference(TextBlock.ForegroundProperty, fgKey);
        }
    }

    private void RenderQuestionStrip()
    {
        if (_stripRefs.Count != _sessionQueue.Count)
        {
            RebuildQuestionStrip();
            return;
        }
        for (int i = 0; i < _stripRefs.Count; i++)
        {
            if (!ReferenceEquals(_stripRefs[i].Item, _sessionQueue[i]))
            {
                RebuildQuestionStrip();
                return;
            }
        }
        UpdateQuestionStripStyles();
    }

    private void OnFlashcardPrevClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        MoveSessionItem(-1);
    }

    private void OnFlashcardNextClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        MoveSessionItem(1);
    }

    private void MoveSessionItem(int delta)
    {
        if (_sessionQueue.Count == 0) return;
        int next = _currentIndex + delta;
        if (next < 0) return;
        if (next >= _sessionQueue.Count)
        {
            ShowSummary();
            return;
        }
        _currentIndex = next;
        LoadCurrentCard();
        Focus();
    }

    private void OnArenaKeyDown(object sender, KeyEventArgs e)
    {
        if (_mode == StudyMode.Flashcard && FlashcardPanel.Visibility == Visibility.Visible)
        {
            switch (e.Key)
            {
                case Key.Space:
                    FlipFlashcard();
                    e.Handled = true;
                    break;
                case Key.R:
                    OnToggleFlashcardReadingClick(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.Left:
                    MoveSessionItem(-1);
                    e.Handled = true;
                    break;
                case Key.Right:
                    MoveSessionItem(1);
                    e.Handled = true;
                    break;
                case Key.D1 or Key.NumPad1:
                    RateCurrentFlashcard(ReviewRating.Again);
                    e.Handled = true;
                    break;
                case Key.D2 or Key.NumPad2:
                    RateCurrentFlashcard(ReviewRating.Hard);
                    e.Handled = true;
                    break;
                case Key.D3 or Key.NumPad3:
                    RateCurrentFlashcard(ReviewRating.Good);
                    e.Handled = true;
                    break;
                case Key.D4 or Key.NumPad4:
                    RateCurrentFlashcard(ReviewRating.Easy);
                    e.Handled = true;
                    break;
            }
        }
        else if (_mode == StudyMode.MultipleChoice || _mode == StudyMode.Listening || (_mode == StudyMode.Combined && McPanel.Visibility == Visibility.Visible))
        {
            if (_mode == StudyMode.Listening && e.Key == Key.Space)
            {
                OnSpeakCurrentClick(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Left)
            {
                MoveSessionItem(-1);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Right)
            {
                MoveSessionItem(1);
                e.Handled = true;
                return;
            }
            if (!_questionAnswered)
            {
                int? opt = e.Key switch
                {
                    Key.D1 or Key.NumPad1 => 0,
                    Key.D2 or Key.NumPad2 => 1,
                    Key.D3 or Key.NumPad3 => 2,
                    Key.D4 or Key.NumPad4 => 3,
                    _ => null
                };
                if (opt.HasValue)
                {
                    SubmitMcChoice(opt.Value);
                    e.Handled = true;
                }
            }
        }
        else if ((_mode == StudyMode.Written || (_mode == StudyMode.Combined && WrittenPanel.Visibility == Visibility.Visible))
                 && !WrittenInputBox.IsKeyboardFocusWithin)
        {
            if (e.Key == Key.Left)
            {
                MoveSessionItem(-1);
                e.Handled = true;
            }
            else if (e.Key == Key.Right)
            {
                MoveSessionItem(1);
                e.Handled = true;
            }
        }
    }
}
