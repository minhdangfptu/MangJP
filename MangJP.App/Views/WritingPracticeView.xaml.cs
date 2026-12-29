using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MangJP.App.Services;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using FlowDirection = System.Windows.FlowDirection;
using UserControl = System.Windows.Controls.UserControl;

namespace MangJP.App.Views;

public partial class WritingPracticeView : UserControl
{
    private sealed record PracticeEntry(string Character, string Reading, string Meaning);

    private List<StudyDeck> _decks = [];
    private List<StudyItem> _allItems = [];
    private List<PracticeEntry> _entries = [];
    private int _currentIdx;
    private readonly Dictionary<string, (int Count, int BestScore, int LastScore)> _practiceStats = new();
    private double _brushSize = 10;

    public Action<string>? OnAnalyzeKanjiRequested { get; set; }

    public WritingPracticeView()
    {
        InitializeComponent();
        ApplyInkAttributes();
        Loaded += (_, _) => ApplyInkAttributes();
        WritingInkCanvas.PreviewMouseDown += (_, _) => ApplyInkAttributes();
    }

    public void LoadData(List<StudyDeck> decks, List<StudyItem> items)
    {
        ApplyInkAttributes();
        _decks = decks
            .OrderByDescending(d => d.Category == DeckCategory.Kanji || d.Title.Contains("Bảng chữ cái", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenByDescending(d => d.CreatedAt)
            .ToList();
        _allItems = items.ToList();

        string? prevDeckId = (WritingDeckCombo.SelectedItem as ComboBoxItem)?.Tag as string;
        WritingDeckCombo.Items.Clear();
        foreach (var d in _decks)
        {
            int count = _allItems.Count(i => i.DeckId == d.Id);
            WritingDeckCombo.Items.Add(new ComboBoxItem
            {
                Content = $"{d.Title} ({count} thẻ)",
                Tag = d.Id
            });
        }

        if (WritingDeckCombo.Items.Count > 0)
        {
            int idx = prevDeckId != null
                ? _decks.FindIndex(d => d.Id == prevDeckId)
                : 0;
            WritingDeckCombo.SelectedIndex = idx >= 0 ? idx : 0;
            LoadEntriesFromSelectedDeck();
        }
        else
        {
            LoadDefaultKanaEntries();
        }
    }

    private void ApplyInkAttributes()
    {
        var fg = TryFindResource("TextPrimary") is SolidColorBrush scb
            ? scb.Color
            : Colors.White;

        WritingInkCanvas.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = fg,
            Width = _brushSize,
            Height = _brushSize,
            FitToCurve = true,
            StylusTip = StylusTip.Ellipse
        };
    }

    private void OnDeckSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded)
            LoadEntriesFromSelectedDeck();
    }

    private void OnSplitModeChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && WritingDeckCombo.SelectedItem != null)
            LoadEntriesFromSelectedDeck();
    }

    private void LoadEntriesFromSelectedDeck()
    {
        if (WritingDeckCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string deckId)
        {
            LoadDefaultKanaEntries();
            return;
        }

        var deckItems = _allItems.Where(i => i.DeckId == deckId).ToList();
        bool split = SplitCharsCheck.IsChecked == true;
        var built = new List<PracticeEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var card in deckItems)
        {
            string rawTerm = card.Term.Trim();
            if (string.IsNullOrWhiteSpace(rawTerm)) continue;

            if (!split || rawTerm.Length <= 1)
            {
                if (seen.Add(rawTerm))
                    built.Add(new PracticeEntry(rawTerm, card.Reading, card.Meaning));
                continue;
            }

            foreach (char ch in rawTerm)
            {
                if (IsJapaneseScriptChar(ch))
                {
                    string s = ch.ToString();
                    if (seen.Add(s))
                        built.Add(new PracticeEntry(s, card.Reading, $"{card.Term} — {card.Meaning}"));
                }
            }
        }

        if (built.Count == 0)
            LoadDefaultKanaEntries();
        else
        {
            _entries = built;
            _currentIdx = 0;
            RenderCharacterGrid();
            ShowCurrentEntry();
        }
    }

    private void LoadDefaultKanaEntries()
    {
        _entries = "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわをん"
            .Select(c => new PracticeEntry(c.ToString(), c.ToString(), $"Chữ {c}"))
            .ToList();
        _currentIdx = 0;
        RenderCharacterGrid();
        ShowCurrentEntry();
    }

    private void OnLoadCustomCharsClick(object sender, RoutedEventArgs e)
    {
        string raw = CustomCharsBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(raw)) return;

        var custom = raw
            .Where(c => !char.IsWhiteSpace(c))
            .Distinct()
            .Select(c => new PracticeEntry(c.ToString(), c.ToString(), $"Ký tự tự chọn: {c}"))
            .ToList();

        if (custom.Count == 0) return;
        _entries = custom;
        _currentIdx = 0;
        RenderCharacterGrid();
        ShowCurrentEntry();
    }

    private static bool IsJapaneseScriptChar(char c) =>
        (c >= '\u3040' && c <= '\u309F') // Hiragana
        || (c >= '\u30A0' && c <= '\u30FF') // Katakana
        || (c >= '\u4E00' && c <= '\u9FFF'); // CJK Kanji

    private void RenderCharacterGrid()
    {
        CharactersGridPanel.Children.Clear();
        for (int i = 0; i < _entries.Count; i++)
        {
            int idx = i;
            bool active = i == _currentIdx;
            var entry = _entries[i];
            bool hasStat = _practiceStats.TryGetValue(entry.Character, out var stat);
            bool isPassed = hasStat && stat.LastScore >= 70;
            bool isFailed = hasStat && stat.LastScore < 70;

            string bgKey = isPassed ? "SuccessBg" : (isFailed ? "DangerBg" : "BgGhost");
            string fgKey = isPassed ? "SuccessFg" : (isFailed ? "DangerFg" : "TextPrimary");
            string borderKey = active ? "TextPrimary" : (isPassed ? "SuccessFg" : (isFailed ? "DangerFg" : "BorderSubtle"));

            var btn = new Button
            {
                Content = entry.Character,
                MinWidth = entry.Character.Length > 1 ? 58 : 45,
                Height = 40,
                FontSize = entry.Character.Length > 2 ? 12 : 17,
                FontWeight = FontWeights.Bold,
                FontFamily = new System.Windows.Media.FontFamily("Yu Gothic UI, Segoe UI"),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 6, 6),
                BorderThickness = new Thickness(active ? 2 : 0.75),
                Style = (Style)FindResource("MiniActionButtonStyle")
            };
            btn.SetResourceReference(BackgroundProperty, bgKey);
            btn.SetResourceReference(ForegroundProperty, fgKey);
            btn.SetResourceReference(BorderBrushProperty, borderKey);
            btn.Click += (_, _) =>
            {
                _currentIdx = idx;
                RenderCharacterGrid();
                ShowCurrentEntry();
            };
            CharactersGridPanel.Children.Add(btn);
        }
    }

    private void ShowCurrentEntry()
    {
        if (_entries.Count == 0) return;
        _currentIdx = Math.Clamp(_currentIdx, 0, _entries.Count - 1);
        var entry = _entries[_currentIdx];

        TargetCharHeader.Text = entry.Character;
        GuideWatermarkText.Text = entry.Character;
        GuideWatermarkText.FontSize = entry.Character.Length switch
        {
            <= 1 => 220,
            2 => 140,
            3 => 100,
            _ => 76
        };
        GuideWatermarkText.Visibility = ShowGuideCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        string readingPart = string.IsNullOrWhiteSpace(entry.Reading) || entry.Reading == entry.Character
            ? string.Empty
            : $" ({entry.Reading})";
        TargetMeaningText.Text = $"{entry.Meaning}{readingPart}";
        UpdateMetaLabel(entry.Character);

        WritingInkCanvas.Strokes.Clear();
        ScoreBanner.Visibility = Visibility.Collapsed;
    }

    private void UpdateMetaLabel(string ch)
    {
        if (_practiceStats.TryGetValue(ch, out var stat))
            TargetMetaText.Text = $"Đã luyện: {stat.Count} lần · Điểm cao nhất: {stat.BestScore}%";
        else
            TargetMetaText.Text = "Tô theo nét hoặc tự viết rồi bấm Chấm điểm";

        bool hasKanji = GeminiParserService.ExtractUniqueKanji(ch).Count > 0;
        AnalyzeKanjiBtn.Visibility = hasKanji ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAnalyzeKanjiClick(object sender, RoutedEventArgs e)
    {
        if (_entries.Count == 0) return;
        OnAnalyzeKanjiRequested?.Invoke(_entries[_currentIdx].Character);
    }

    private void OnPrevCharClick(object sender, RoutedEventArgs e)
    {
        if (_entries.Count == 0) return;
        _currentIdx = (_currentIdx - 1 + _entries.Count) % _entries.Count;
        RenderCharacterGrid();
        ShowCurrentEntry();
    }

    private void OnNextCharClick(object sender, RoutedEventArgs e)
    {
        if (_entries.Count == 0) return;
        _currentIdx = (_currentIdx + 1) % _entries.Count;
        RenderCharacterGrid();
        ShowCurrentEntry();
    }

    private void OnRandomCharClick(object sender, RoutedEventArgs e)
    {
        if (_entries.Count <= 1) return;
        _currentIdx = Random.Shared.Next(_entries.Count);
        RenderCharacterGrid();
        ShowCurrentEntry();
    }

    private void OnSpeakCharClick(object sender, RoutedEventArgs e)
    {
        if (_entries.Count == 0) return;
        var entry = _entries[_currentIdx];
        JapaneseTtsService.SpeakAsync(entry.Character);
    }

    private void OnGuideToggleChanged(object sender, RoutedEventArgs e)
    {
        if (GuideWatermarkText != null)
            GuideWatermarkText.Visibility = ShowGuideCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnBrushSizeClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && double.TryParse(btn.Tag?.ToString(), out double size))
        {
            _brushSize = size;
            ApplyInkAttributes();
        }
    }

    private void OnUndoStrokeClick(object sender, RoutedEventArgs e)
    {
        if (WritingInkCanvas.Strokes.Count > 0)
            WritingInkCanvas.Strokes.RemoveAt(WritingInkCanvas.Strokes.Count - 1);
    }

    private void OnClearCanvasClick(object sender, RoutedEventArgs e)
    {
        WritingInkCanvas.Strokes.Clear();
        ScoreBanner.Visibility = Visibility.Collapsed;
    }

    private void OnStrokeCollected(object sender, InkCanvasStrokeCollectedEventArgs e)
    {
        // Hide stale score while user continues drawing
        ScoreBanner.Visibility = Visibility.Collapsed;
    }

    private void OnGradeClick(object sender, RoutedEventArgs e)
    {
        if (_entries.Count == 0) return;
        if (WritingInkCanvas.Strokes.Count == 0)
        {
            ScoreBanner.Visibility = Visibility.Visible;
            ScoreResultText.Text = "Bạn hãy viết lên bảng trước khi bấm Chấm điểm nhé!";
            ScoreResultText.SetResourceReference(TextBlock.ForegroundProperty, "WarningFg");
            return;
        }

        var entry = _entries[_currentIdx];
        int score = ComputeSimilarityScore(entry.Character, WritingInkCanvas.Strokes);

        var prev = _practiceStats.GetValueOrDefault(entry.Character);
        _practiceStats[entry.Character] = (prev.Count + 1, Math.Max(prev.BestScore, score), score);
        UpdateMetaLabel(entry.Character);
        RenderCharacterGrid();

        string verdict = score >= 70
            ? $"✨ Đạt! Độ khớp {score}% — Nét cân đối và rõ ràng!"
            : $"💪 Chưa đạt ({score}% < 70%) — Bật 'Hiện chữ mờ' để tô lại chuẩn hơn nhé!";
        string fgKey = score >= 70 ? "SuccessFg" : "DangerFg";

        ScoreBanner.Visibility = Visibility.Visible;
        ScoreResultText.Text = verdict;
        ScoreResultText.SetResourceReference(TextBlock.ForegroundProperty, fgKey);
    }

    private static int ComputeSimilarityScore(string targetChar, StrokeCollection strokes)
    {
        const int size = 128;
        const int pad = 16;

        // 1. Render reference character centered onto 128x128
        var refVisual = new DrawingVisual();
        using (var dc = refVisual.RenderOpen())
        {
            dc.DrawRectangle(System.Windows.Media.Brushes.Black, null, new Rect(0, 0, size, size));
            double fontSize = targetChar.Length switch
            {
                <= 1 => 84,
                2 => 54,
                3 => 38,
                _ => 28
            };
            var ft = new FormattedText(
                targetChar,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new System.Windows.Media.FontFamily("Yu Gothic UI, Meiryo, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                fontSize,
                System.Windows.Media.Brushes.White,
                1.0);
            var origin = new System.Windows.Point((size - ft.Width) / 2.0, (size - ft.Height) / 2.0);
            dc.DrawText(ft, origin);
        }

        // 2. Render user strokes scaled from 340x340 to 128x128
        var userVisual = new DrawingVisual();
        using (var dc = userVisual.RenderOpen())
        {
            dc.DrawRectangle(System.Windows.Media.Brushes.Black, null, new Rect(0, 0, size, size));
            double scale = (double)size / 340.0;
            dc.PushTransform(new ScaleTransform(scale, scale));
            var whiteStrokes = new StrokeCollection();
            foreach (var s in strokes)
            {
                var copy = s.Clone();
                copy.DrawingAttributes.Color = Colors.White;
                copy.DrawingAttributes.Width = Math.Max(10, copy.DrawingAttributes.Width);
                copy.DrawingAttributes.Height = Math.Max(10, copy.DrawingAttributes.Height);
                whiteStrokes.Add(copy);
            }
            whiteStrokes.Draw(dc);
            dc.Pop();
        }

        bool[,] refMask = ExtractMask(refVisual, size);
        bool[,] userMask = ExtractMask(userVisual, size);

        // Strict tolerance so sloppy, zig-zag, or over-filled strokes cannot game the score
        bool[,] refDilated = Dilate(refMask, size, 2);
        bool[,] userDilated = Dilate(userMask, size, 1);

        int refTotal = 0, refCovered = 0;
        int userTotal = 0, userInBounds = 0;
        int canvasArea = 0;

        for (int y = pad / 2; y < size - pad / 2; y++)
        {
            for (int x = pad / 2; x < size - pad / 2; x++)
            {
                canvasArea++;
                if (refMask[y, x])
                {
                    refTotal++;
                    if (userDilated[y, x]) refCovered++;
                }
                if (userMask[y, x])
                {
                    userTotal++;
                    if (refDilated[y, x]) userInBounds++;
                }
            }
        }

        if (refTotal == 0 || userTotal == 0 || canvasArea == 0)
            return 0;

        double recall = (double)refCovered / refTotal;
        double precision = (double)userInBounds / userTotal;
        double f1 = (recall + precision) > 0 ? (2 * recall * precision) / (recall + precision) : 0;

        // Compute total pen travel distance in 128x128 space to catch back-and-forth scribbles
        double totalLength = 0;
        double strokeScale = (double)size / 340.0;
        foreach (var s in strokes)
        {
            var pts = s.StylusPoints;
            for (int i = 1; i < pts.Count; i++)
            {
                double dx = (pts[i].X - pts[i - 1].X) * strokeScale;
                double dy = (pts[i].Y - pts[i - 1].Y) * strokeScale;
                totalLength += Math.Sqrt(dx * dx + dy * dy);
            }
        }

        // Penalize heavily when user scribbles / fills too much area / goes out of glyph bounds / draws too little
        double inkRatio = (double)userTotal / refTotal;
        double fillFraction = (double)userTotal / canvasArea;
        double rawScore = f1;

        if (precision < 0.72)
            rawScore *= Math.Pow(Math.Max(0.1, precision / 0.72), 1.8);
        if (recall < 0.55)
            rawScore *= Math.Max(0.15, recall / 0.55);

        if (fillFraction > 0.30 || inkRatio > 2.6)
            rawScore *= 0.14;
        else if (inkRatio > 1.7)
            rawScore *= Math.Max(0.22, 1.0 - (inkRatio - 1.7) * 0.75);
        else if (inkRatio < 0.30)
            rawScore *= Math.Max(0.20, inkRatio / 0.30);

        // Excess overlapping pen travel (typical of frantic zig-zag scribbling)
        double travelRatio = totalLength / Math.Max(1.0, refTotal);
        if (travelRatio > 0.85)
            rawScore *= Math.Max(0.20, 1.0 - (travelRatio - 0.85) * 0.65);

        return Math.Clamp((int)Math.Round(rawScore * 100), 1, 99);
    }

    private static bool[,] ExtractMask(DrawingVisual visual, int size)
    {
        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        byte[] pixels = new byte[size * size * 4];
        rtb.CopyPixels(pixels, size * 4, 0);

        var mask = new bool[size, size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int idx = (y * size + x) * 4;
                mask[y, x] = pixels[idx] > 40 || pixels[idx + 1] > 40 || pixels[idx + 2] > 40;
            }
        }
        return mask;
    }

    private static bool[,] Dilate(bool[,] src, int size, int radius)
    {
        var dst = new bool[size, size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                if (!src[y, x]) continue;
                int minY = Math.Max(0, y - radius);
                int maxY = Math.Min(size - 1, y + radius);
                int minX = Math.Max(0, x - radius);
                int maxX = Math.Min(size - 1, x + radius);
                for (int yy = minY; yy <= maxY; yy++)
                    for (int xx = minX; xx <= maxX; xx++)
                        dst[yy, xx] = true;
            }
        }
        return dst;
    }
}
