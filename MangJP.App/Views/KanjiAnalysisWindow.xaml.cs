using System.Windows;
using System.Windows.Controls;
using MangJP.App.Services;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;

namespace MangJP.App.Views;

public partial class KanjiAnalysisWindow : Window
{
    private readonly DatabaseStore _store;
    private readonly AppSettings _settings;
    private readonly GeminiParserService _gemini = new();
    private readonly List<string> _kanjiList;
    private readonly Action<AiTokenUsage?>? _onAiUsage;
    private string _activeKanji = string.Empty;
    private KanjiAnalysis? _currentAnalysis;
    private CancellationTokenSource? _cts;

    public KanjiAnalysisWindow(
        DatabaseStore store,
        AppSettings settings,
        List<string> kanjiList,
        Action<AiTokenUsage?>? onAiUsage = null)
    {
        InitializeComponent();
        _store = store;
        _settings = settings;
        _kanjiList = kanjiList;
        _onAiUsage = onAiUsage;

        Closed += (_, _) => _cts?.Cancel();

        if (_kanjiList.Count > 0)
        {
            _activeKanji = _kanjiList[0];
            RenderTabs();
            _ = LoadKanjiAsync(_activeKanji, forceRefresh: false);
        }
    }

    public static void OpenForText(
        Window? owner,
        DatabaseStore store,
        AppSettings settings,
        string? text,
        Action<AiTokenUsage?>? onAiUsage = null)
    {
        var kanjis = GeminiParserService.ExtractUniqueKanji(text);
        if (kanjis.Count == 0) return;

        var win = new KanjiAnalysisWindow(store, settings, kanjis, onAiUsage);
        if (owner != null)
            win.Owner = owner;
        win.ShowDialog();
    }

    private void RenderTabs()
    {
        KanjiTabsPanel.Children.Clear();
        if (_kanjiList.Count <= 1)
        {
            KanjiTabsPanel.Visibility = Visibility.Collapsed;
            return;
        }

        KanjiTabsPanel.Visibility = Visibility.Visible;
        foreach (string k in _kanjiList)
        {
            bool active = k == _activeKanji;
            var btn = new Button
            {
                Content = k,
                Width = 42,
                Height = 36,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 6, 4),
                Style = (Style)FindResource(active ? "PrimaryButtonStyle" : "GhostButtonStyle"),
                Padding = new Thickness(0)
            };
            btn.Click += (_, _) =>
            {
                if (_activeKanji == k) return;
                _activeKanji = k;
                RenderTabs();
                _ = LoadKanjiAsync(k, forceRefresh: false);
            };
            KanjiTabsPanel.Children.Add(btn);
        }
    }

    private async Task LoadKanjiAsync(string kanji, bool forceRefresh)
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _currentAnalysis = null;
        CacheBadge.Visibility = Visibility.Collapsed;
        ContentScroll.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Collapsed;
        LoadingTitleText.Text = $"Đang phân tích chữ \"{kanji}\"...";
        LoadingPanel.Visibility = Visibility.Visible;
        RefreshBtn.IsEnabled = false;

        try
        {
            if (!forceRefresh)
            {
                var cached = await _store.GetKanjiAnalysisAsync(_settings, kanji);
                if (ct.IsCancellationRequested) return;
                if (cached != null)
                {
                    DisplayAnalysis(cached, fromCache: true);
                    return;
                }
            }

            var res = await _gemini.AnalyzeKanjiAsync(_settings.GeminiApiKey, _settings.GeminiModel, kanji, ct);
            if (ct.IsCancellationRequested) return;

            if (res.Usage != null)
                _onAiUsage?.Invoke(res.Usage);

            if (!res.Success || res.Analysis == null)
            {
                ShowError(res.ErrorMessage ?? "Không thể phân tích chữ Kanji này.");
                return;
            }

            await _store.SaveKanjiAnalysisAsync(_settings, res.Analysis);
            if (ct.IsCancellationRequested) return;

            DisplayAnalysis(res.Analysis, fromCache: false);
        }
        catch (OperationCanceledException)
        {
            // Ignore canceled switch
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
                ShowError(ex.Message);
        }
        finally
        {
            if (!ct.IsCancellationRequested)
                RefreshBtn.IsEnabled = true;
        }
    }

    private void DisplayAnalysis(KanjiAnalysis a, bool fromCache)
    {
        _currentAnalysis = a;
        HeroKanjiText.Text = a.Kanji;
        SinoViText.Text = string.IsNullOrWhiteSpace(a.SinoVietnamese) ? "HÁN VIỆT" : a.SinoVietnamese.ToUpperInvariant();
        StrokeInfoText.Text = a.StrokeInfo;
        MeaningText.Text = string.IsNullOrWhiteSpace(a.Meaning) ? "--" : a.Meaning;
        OnYomiText.Text = string.IsNullOrWhiteSpace(a.OnYomi) ? "—" : a.OnYomi;
        KunYomiText.Text = string.IsNullOrWhiteSpace(a.KunYomi) ? "—" : a.KunYomi;
        RadicalsText.Text = string.IsNullOrWhiteSpace(a.Radicals) ? "—" : a.Radicals;
        MnemonicText.Text = string.IsNullOrWhiteSpace(a.Mnemonic) ? "—" : a.Mnemonic;

        CompoundsPanel.Children.Clear();
        if (a.Compounds.Count == 0)
        {
            CompoundsPanel.Children.Add(new TextBlock
            {
                Text = "Chưa có từ ghép mẫu.",
                FontSize = 12,
                Foreground = (Brush)FindResource("TextMuted")
            });
        }
        else
        {
            foreach (var c in a.Compounds)
            {
                var card = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    BorderThickness = new Thickness(0.75),
                    Padding = new Thickness(12, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 6)
                };
                card.SetResourceReference(Border.BackgroundProperty, "BgSubCard");
                card.SetResourceReference(Border.BorderBrushProperty, "BorderDivider");

                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                string title = string.IsNullOrWhiteSpace(c.Reading) ? c.Word : $"{c.Word}  ({c.Reading})";
                var wordTb = new TextBlock
                {
                    Text = title,
                    FontSize = 13.5,
                    FontWeight = FontWeights.Bold,
                    TextWrapping = TextWrapping.Wrap
                };
                wordTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
                info.Children.Add(wordTb);

                if (!string.IsNullOrWhiteSpace(c.Meaning))
                {
                    var meaningTb = new TextBlock
                    {
                        Text = c.Meaning,
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 2, 0, 0)
                    };
                    meaningTb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
                    info.Children.Add(meaningTb);
                }

                Grid.SetColumn(info, 0);
                row.Children.Add(info);

                var speakBtn = new Button
                {
                    Content = "🔊",
                    Style = (Style)FindResource("MiniActionButtonStyle"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                string toSpeak = string.IsNullOrWhiteSpace(c.Reading) ? c.Word : c.Reading;
                speakBtn.Click += (_, _) => JapaneseTtsService.SpeakAsync(toSpeak);
                Grid.SetColumn(speakBtn, 1);
                row.Children.Add(speakBtn);

                card.Child = row;
                CompoundsPanel.Children.Add(card);
            }
        }

        CacheBadgeText.Text = fromCache ? "💾 Đã lưu cache" : "✨ Vừa phân tích AI";
        CacheBadge.Visibility = Visibility.Visible;
        LoadingPanel.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Collapsed;
        ContentScroll.Visibility = Visibility.Visible;
    }

    private void ShowError(string message)
    {
        LoadingPanel.Visibility = Visibility.Collapsed;
        ContentScroll.Visibility = Visibility.Collapsed;
        ErrorText.Text = message;
        ErrorPanel.Visibility = Visibility.Visible;
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_activeKanji))
            _ = LoadKanjiAsync(_activeKanji, forceRefresh: true);
    }

    private void OnSpeakKanjiClick(object sender, RoutedEventArgs e)
    {
        string text = _currentAnalysis != null && !string.IsNullOrWhiteSpace(_currentAnalysis.KunYomi)
            ? _currentAnalysis.Kanji
            : _activeKanji;
        if (!string.IsNullOrWhiteSpace(text))
            JapaneseTtsService.SpeakAsync(text);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
