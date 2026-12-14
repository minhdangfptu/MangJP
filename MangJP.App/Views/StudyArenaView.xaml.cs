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
    Written,
    Combined,
    Match
}

public partial class StudyArenaView : UserControl
{
    private List<StudyItem> _allDeckItems = [];
    private List<StudyItem> _sessionQueue = [];
    private List<StudyItem> _wrongItems = [];
    private readonly Dictionary<string, int> _combinedStages = new(); // 0=MC, 1=Written, 2=Mastered

    private StudyDeck? _currentDeck;
    private StudyMode _mode = StudyMode.Flashcard;
    private int _currentIndex;
    private bool _isFlipped;
    private bool _questionAnswered;
    private int _correctInSession;
    private int _totalAttempts;
    private MultipleChoiceQuestion? _currentMc;

    // Match game state
    private readonly Stopwatch _matchStopwatch = new();
    private readonly DispatcherTimer _matchUiTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private Button? _firstMatchBtn;
    private int _matchPairsRemaining;
    private int _matchCombo;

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
    }

    public void StartSession(string title, StudyDeck? deck, List<StudyItem> items, StudyMode mode)
    {
        _currentDeck = deck;
        _allDeckItems = items.ToList();
        _mode = mode;
        ArenaDeckTitle.Text = title;

        RestartCurrentMode();
        Focus();
    }

    private void RestartCurrentMode()
    {
        _matchStopwatch.Stop();
        _matchUiTimer.Stop();

        UpdateModeButtons();

        if (_allDeckItems.Count == 0)
        {
            ShowOnlyPanel(EmptyStatePanel);
            ProgressBadgeText.Text = "0 / 0";
            ProgressFill.Width = 0;
            return;
        }

        _wrongItems.Clear();
        _correctInSession = 0;
        _totalAttempts = 0;
        _currentIndex = 0;

        if (_mode == StudyMode.Match)
        {
            StartMatchGame();
            return;
        }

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
        Button[] buttons = [ModeFlashcardBtn, ModeMcBtn, ModeWrittenBtn, ModeCombinedBtn, ModeMatchBtn];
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
        double maxWidth = Math.Max(ActualWidth - 40, 200);
        UiAnimations.AnimateWidth(ProgressFill, maxWidth * ratio);
    }

    private StudyItem? CurrentItem =>
        _currentIndex >= 0 && _currentIndex < _sessionQueue.Count
            ? _sessionQueue[_currentIndex]
            : null;

    private void LoadCurrentCard()
    {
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

            // Pick next non-mastered item
            _currentIndex = _sessionQueue.IndexOf(remaining[0]);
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
        var current = _sessionQueue[_currentIndex];

        switch (_mode)
        {
            case StudyMode.Flashcard:
                ShowFlashcardFor(current);
                break;
            case StudyMode.MultipleChoice:
                ShowMultipleChoiceFor(current, "Trắc nghiệm · Chọn nghĩa tiếng Việt đúng");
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
        FcReadingText.Text = string.IsNullOrWhiteSpace(item.Reading) || item.Reading == item.Term ? string.Empty : item.Reading;
        FcMeaningText.Text = item.Meaning;
        FcExampleJpText.Text = item.ExampleJp;
        FcExampleViText.Text = item.ExampleVi;
        FcNoteText.Text = string.IsNullOrWhiteSpace(item.Note) ? string.Empty : $"💡 {item.Note}";

        RateAgainHint.Text = SpacedRepetitionEngine.PreviewNextIntervalLabel(item, ReviewRating.Again);
        RateHardHint.Text = SpacedRepetitionEngine.PreviewNextIntervalLabel(item, ReviewRating.Hard);
        RateGoodHint.Text = SpacedRepetitionEngine.PreviewNextIntervalLabel(item, ReviewRating.Good);
        RateEasyHint.Text = SpacedRepetitionEngine.PreviewNextIntervalLabel(item, ReviewRating.Easy);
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
        if (rating == ReviewRating.Again)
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

    // ==================== 2. MULTIPLE CHOICE ====================
    private void ShowMultipleChoiceFor(StudyItem item, string stageLabel)
    {
        ShowOnlyPanel(McPanel);
        _questionAnswered = false;
        McFeedbackBox.Visibility = Visibility.Collapsed;
        McStageLabel.Text = stageLabel;

        _currentMc = QuizEngine.BuildMultipleChoice(item, _allDeckItems);
        McPromptText.Text = _currentMc.Prompt;
        McSubPromptText.Text = _currentMc.SubPrompt;

        Button[] opts = [McOpt0, McOpt1, McOpt2, McOpt3];
        for (int i = 0; i < 4; i++)
        {
            opts[i].Content = $"{i + 1}. {_currentMc.Options[i]}";
            opts[i].IsEnabled = true;
            opts[i].FontWeight = FontWeights.Normal;
            opts[i].BorderThickness = new Thickness(0.75);
            opts[i].SetResourceReference(BackgroundProperty, "BgGhost");
            opts[i].SetResourceReference(BorderBrushProperty, "BorderSubtle");
            opts[i].SetResourceReference(ForegroundProperty, "TextPrimary");
        }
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
        }
        else
        {
            _correctInSession++;
            if (_mode == StudyMode.Combined)
            {
                _combinedStages[_currentMc.Item.Id] = 1;
                _sessionQueue.Remove(_currentMc.Item);
                _sessionQueue.Add(_currentMc.Item);
            }
        }

        McFeedbackBox.Visibility = Visibility.Visible;
        McFeedbackTitle.Text = isCorrect ? "✅ Chính xác!" : $"❌ Chưa đúng — Đáp án: {_currentMc.Options[_currentMc.CorrectIndex]}";
        McFeedbackTitle.SetResourceReference(TextBlock.ForegroundProperty, isCorrect ? "ToastSuccessFg" : "DangerFg");
        McFeedbackDetail.Text = string.IsNullOrWhiteSpace(_currentMc.Item.ExampleJp)
            ? _currentMc.Item.Note
            : $"{_currentMc.Item.ExampleJp} ({_currentMc.Item.ExampleVi})";

        OnItemReviewed?.Invoke(_currentMc.Item, isCorrect ? ReviewRating.Good : ReviewRating.Again);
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
            OnItemReviewed?.Invoke(item, ReviewRating.Good);
            if (_mode == StudyMode.Combined)
                _combinedStages[item.Id] = 2;
        }
        else
        {
            if (!_wrongItems.Contains(item)) _wrongItems.Add(item);
            OnItemReviewed?.Invoke(item, ReviewRating.Again);
            if (_mode == StudyMode.Combined)
            {
                _combinedStages[item.Id] = 0;
                _sessionQueue.Remove(item);
                _sessionQueue.Add(item);
            }
        }

        WrittenFeedbackBox.Visibility = Visibility.Visible;
        string expected = string.IsNullOrWhiteSpace(item.Reading) || item.Reading == item.Term
            ? item.Term
            : $"{item.Term} ({item.Reading})";
        WrittenFeedbackTitle.Text = isCorrect ? $"✅ Chuẩn xác! {expected}" : $"❌ Đáp án đúng: {expected}";
        WrittenFeedbackTitle.Foreground = (Brush)FindResource(isCorrect ? "AccentSoftFg" : "DangerFg");
        WrittenFeedbackDetail.Text = item.ExampleJp;
    }

    private void OnQuizNextClick(object sender, RoutedEventArgs e)
    {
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
            var btn = new Button
            {
                Content = new TextBlock
                {
                    Text = tile.Label,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    FontSize = tile.IsJp ? 15 : 13,
                    FontWeight = tile.IsJp ? FontWeights.SemiBold : FontWeights.Normal,
                    FontFamily = new System.Windows.Media.FontFamily("Yu Gothic UI, Segoe UI")
                },
                Style = (Style)FindResource("GhostButtonStyle"),
                Margin = new Thickness(6),
                Padding = new Thickness(10),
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

    private void OnModeSwitchClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && Enum.TryParse<StudyMode>(tag, out var newMode))
        {
            _mode = newMode;
            RestartCurrentMode();
        }
    }

    private void OnSpeakCurrentClick(object sender, RoutedEventArgs e)
    {
        if (CurrentItem != null)
            JapaneseTtsService.SpeakAsync(string.IsNullOrWhiteSpace(CurrentItem.Reading) ? CurrentItem.Term : CurrentItem.Reading);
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
        else if ((_mode == StudyMode.MultipleChoice || (_mode == StudyMode.Combined && McPanel.Visibility == Visibility.Visible))
                 && !_questionAnswered)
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
}
