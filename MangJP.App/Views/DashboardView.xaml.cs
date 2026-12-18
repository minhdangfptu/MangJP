using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MangJP.App.Services;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using UserControl = System.Windows.Controls.UserControl;

namespace MangJP.App.Views;

public partial class DashboardView : UserControl
{
    private MangJpDatabase _db = new();
    private AppSettings _settings = new();
    private bool _isCloudConnected;
    private string _syncMessage = string.Empty;
    private int _trendDays = 7;

    public Action? OnSyncNowRequested { get; set; }
    public Action<List<StudyItem>>? OnStartWeakStudyRequested { get; set; }

    public DashboardView()
    {
        InitializeComponent();
        UpdateRangeButtons();
    }

    public void LoadData(MangJpDatabase db, AppSettings settings, bool isCloudConnected, string syncMessage)
    {
        _db = db;
        _settings = settings;
        _isCloudConnected = isCloudConnected;
        _syncMessage = syncMessage;
        RenderAll();
    }

    private void OnRangeClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out int d))
        {
            _trendDays = d;
            UpdateRangeButtons();
            RenderTrendChart();
        }
    }

    private void UpdateRangeButtons()
    {
        Button[] btns = [Range7Btn, Range14Btn, Range30Btn];
        foreach (var b in btns)
        {
            bool active = b.Tag?.ToString() == _trendDays.ToString();
            b.SetResourceReference(BorderBrushProperty, active ? "AccentPrimary" : "BorderSubtle");
            b.SetResourceReference(BackgroundProperty, active ? "AccentSoftBg" : "BgGhost");
            b.SetResourceReference(ForegroundProperty, active ? "AccentSoftFg" : "TextPrimary");
        }
    }

    private void OnSyncNowClick(object sender, RoutedEventArgs e) => OnSyncNowRequested?.Invoke();

    private void OnQuickWeakStudyClick(object sender, RoutedEventArgs e)
    {
        var weak = StudyAnalyticsService.SelectWeakItems(_db.Items, 15);
        OnStartWeakStudyRequested?.Invoke(weak);
    }

    private void RenderAll()
    {
        var now = DateTime.Now;
        var summary = SpacedRepetitionEngine.GetDueSummary(_db.Items, now);

        bool loggedIn = !string.IsNullOrWhiteSpace(_settings.CurrentUsername);
        if (!loggedIn)
        {
            DashSyncStatusText.Text = "💾 Chế độ Khách (chỉ lưu trên máy này · hãy đăng nhập để đồng bộ trực tuyến)";
            DashSyncStatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        }
        else if (_isCloudConnected)
        {
            string cleanSyncMsg = _syncMessage.TrimStart('☁', ' ');
            DashSyncStatusText.Text = $"☁ {cleanSyncMsg} · Tài khoản: {_settings.CurrentUsername}";
            DashSyncStatusText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
        }
        else
        {
            DashSyncStatusText.Text = $"⚠ Chưa đồng bộ trực tuyến ({_syncMessage}) — Bấm 'Đồng bộ ngay' khi có mạng";
            DashSyncStatusText.SetResourceReference(TextBlock.ForegroundProperty, "WarningFg");
        }

        int todayReviews = _db.ReviewsTodayDate?.Date == DateTime.Today ? _db.TotalReviewsToday : 0;
        var todayLog = _db.StudyLogs.FirstOrDefault(l => l.Date == DateTime.Today.ToString("yyyy-MM-dd"));
        int accuracy = todayLog is { ReviewCount: > 0 }
            ? (int)Math.Round(todayLog.CorrectCount * 100.0 / todayLog.ReviewCount)
            : 100;

        KpiStreakText.Text = $"{_db.DailyStreak} ngày";
        KpiTodayText.Text = todayReviews.ToString();
        KpiTodaySubText.Text = todayLog is { ReviewCount: > 0 } ? $"Chính xác hôm nay: {accuracy}%" : "Chưa có lượt ôn hôm nay";
        KpiMasteredText.Text = $"{summary.MasteredCount} / {summary.TotalCount}";
        double masteredPct = summary.TotalCount == 0 ? 0 : summary.MasteredCount * 100.0 / summary.TotalCount;
        KpiMasteredPctText.Text = $"{masteredPct:0.#}% kho từ vựng";

        KpiDueText.Text = summary.TotalDueCount.ToString();
        KpiDueSubText.Text = $"{summary.ForgottenCount} quên · {summary.MemorizedDueCount} đến hạn";

        _settings.EnsureAiUsageDate();
        KpiAiTokensText.Text = FormatTokens(_settings.AiTotalTokensToday);
        KpiAiReqsText.Text = $"{_settings.AiRequestsToday} lượt · Tổng {FormatTokens(_settings.AiTotalTokensAllTime)}";

        RenderTrendChart();
        RenderForecastChart();
        RenderBreakdown(summary);
        RenderWeakItems();
    }

    private void RenderTrendChart()
    {
        TrendChartGrid.Children.Clear();
        TrendChartGrid.ColumnDefinitions.Clear();

        var points = StudyAnalyticsService.BuildDailyTrend(_db, DateTime.Today, _trendDays);
        int maxVal = Math.Max(1, points.Max(p => Math.Max(p.ReviewCount, p.AddedCardsCount)));
        const double maxBarHeight = 122;

        for (int i = 0; i < points.Count; i++)
        {
            TrendChartGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var pt = points[i];

            var colStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                ToolTip = $"{pt.Date:dd/MM/yyyy}\n• Lượt ôn: {pt.ReviewCount}\n• Thẻ mới: {pt.AddedCardsCount}"
            };

            if (pt.ReviewCount > 0 || pt.AddedCardsCount > 0)
            {
                colStack.Children.Add(new TextBlock
                {
                    Text = pt.ReviewCount > 0 ? pt.ReviewCount.ToString() : $"+{pt.AddedCardsCount}",
                    FontSize = _trendDays > 14 ? 8.5 : 10,
                    Foreground = (Brush)FindResource("TextSecondary"),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 3)
                });
            }

            var barsRow = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom
            };

            double revH = pt.ReviewCount == 0 ? 3 : Math.Max(6, maxBarHeight * pt.ReviewCount / maxVal);
            double barW = _trendDays > 14 ? 6 : (_trendDays > 7 ? 10 : 14);
            var revBar = new Border
            {
                Width = barW,
                Height = revH,
                CornerRadius = new CornerRadius(3, 3, 0, 0),
                Background = (Brush)FindResource(pt.ReviewCount > 0 ? "AccentPrimary" : "BgGhost"),
                VerticalAlignment = VerticalAlignment.Bottom
            };
            barsRow.Children.Add(revBar);

            if (pt.AddedCardsCount > 0)
            {
                double addH = Math.Max(6, maxBarHeight * pt.AddedCardsCount / maxVal);
                barsRow.Children.Add(new Border
                {
                    Width = Math.Max(4, barW - 2),
                    Height = addH,
                    CornerRadius = new CornerRadius(3, 3, 0, 0),
                    Background = (Brush)FindResource("InfoFg"),
                    Margin = new Thickness(2, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Bottom
                });
            }

            colStack.Children.Add(barsRow);

            bool showLabel = _trendDays <= 7 || i % (_trendDays == 14 ? 2 : 5) == 0 || i == points.Count - 1;
            colStack.Children.Add(new TextBlock
            {
                Text = showLabel ? pt.Date.ToString("dd/MM") : string.Empty,
                FontSize = 9.5,
                Foreground = (Brush)FindResource(pt.Date == DateTime.Today ? "AccentSoftFg" : "TextMuted"),
                FontWeight = pt.Date == DateTime.Today ? FontWeights.Bold : FontWeights.Normal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 5, 0, 0)
            });

            Grid.SetColumn(colStack, i);
            TrendChartGrid.Children.Add(colStack);
        }
    }

    private void RenderForecastChart()
    {
        ForecastChartGrid.Children.Clear();
        ForecastChartGrid.ColumnDefinitions.Clear();

        var points = StudyAnalyticsService.BuildDueForecast(_db.Items, DateTime.Now, 7);
        int maxVal = Math.Max(1, points.Max(p => p.DueCount));
        const double maxBarHeight = 122;

        for (int i = 0; i < points.Count; i++)
        {
            ForecastChartGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var pt = points[i];

            var colStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                ToolTip = $"{(i == 0 ? "Hôm nay (gồm quá hạn)" : pt.Date.ToString("dd/MM"))}: {pt.DueCount} thẻ"
            };

            colStack.Children.Add(new TextBlock
            {
                Text = pt.DueCount.ToString(),
                FontSize = 10,
                Foreground = (Brush)FindResource("TextSecondary"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 3)
            });

            double h = pt.DueCount == 0 ? 4 : Math.Max(8, maxBarHeight * pt.DueCount / maxVal);
            colStack.Children.Add(new Border
            {
                Width = 18,
                Height = h,
                CornerRadius = new CornerRadius(4, 4, 0, 0),
                Background = (Brush)FindResource(i == 0 && pt.DueCount > 0 ? "WarningFg" : (pt.DueCount > 0 ? "AccentSoftFg" : "BgGhost"))
            });

            colStack.Children.Add(new TextBlock
            {
                Text = i == 0 ? "H.nay" : pt.Date.ToString("dd/MM"),
                FontSize = 9.5,
                Foreground = (Brush)FindResource(i == 0 ? "WarningFg" : "TextMuted"),
                FontWeight = i == 0 ? FontWeights.Bold : FontWeights.Normal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 5, 0, 0)
            });

            Grid.SetColumn(colStack, i);
            ForecastChartGrid.Children.Add(colStack);
        }
    }

    private void RenderBreakdown(DueSummary summary)
    {
        BreakdownPanel.Children.Clear();
        int total = Math.Max(1, summary.TotalCount);

        void AddMeter(string label, int count, string brushKey)
        {
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 9) };
            var header = new Grid();
            header.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12,
                Foreground = (Brush)FindResource("TextPrimary")
            });
            header.Children.Add(new TextBlock
            {
                Text = $"{count} ({count * 100.0 / total:0.#}%)",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("TextSecondary"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right
            });
            row.Children.Add(header);

            var track = new Border
            {
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = (Brush)FindResource("BgGhost"),
                Margin = new Thickness(0, 4, 0, 0)
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, count), GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, total - count), GridUnitType.Star) });
            var fill = new Border
            {
                CornerRadius = new CornerRadius(3),
                Background = (Brush)FindResource(brushKey)
            };
            Grid.SetColumn(fill, 0);
            grid.Children.Add(fill);
            track.Child = grid;
            row.Children.Add(track);

            BreakdownPanel.Children.Add(row);
        }

        int learningOnly = Math.Max(0, summary.TotalCount - summary.NewCount - summary.ForgottenCount - summary.MasteredCount);
        AddMeter("🏆 Đã thuộc", summary.MasteredCount, "AccentPrimary");
        AddMeter("📘 Đang học", learningOnly, "InfoFg");
        AddMeter("🔴 Chưa nhớ", summary.ForgottenCount, "DangerFg");
        AddMeter("🆕 Thẻ mới", summary.NewCount, "TextMuted");

        BreakdownPanel.Children.Add(new Border
        {
            Height = 1,
            Background = (Brush)FindResource("BorderDivider"),
            Margin = new Thickness(0, 4, 0, 10)
        });

        var deckMap = _db.Decks.ToDictionary(d => d.Id, d => d.Category);
        foreach (DeckCategory cat in Enum.GetValues<DeckCategory>())
        {
            int catItems = _db.Items.Count(i => deckMap.TryGetValue(i.DeckId, out var c) && c == cat);
            int catDecks = _db.Decks.Count(d => d.Category == cat);
            var line = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            line.Children.Add(new TextBlock
            {
                Text = $"• {cat.ToDisplayName()} ({catDecks} bộ)",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("TextSecondary")
            });
            line.Children.Add(new TextBlock
            {
                Text = $"{catItems} thẻ",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("TextPrimary"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right
            });
            BreakdownPanel.Children.Add(line);
        }
    }

    private void RenderWeakItems()
    {
        WeakItemsPanel.Children.Clear();
        var weak = StudyAnalyticsService.SelectWeakItems(_db.Items, 8);
        if (weak.Count == 0)
        {
            WeakItemsPanel.Children.Add(new TextBlock
            {
                Text = "Chưa có thẻ nào trong thư viện.",
                FontSize = 12,
                Foreground = (Brush)FindResource("TextMuted"),
                Margin = new Thickness(0, 10, 0, 0)
            });
            return;
        }

        foreach (var item in weak)
        {
            var card = new Border
            {
                Background = (Brush)FindResource("BgSubCard"),
                BorderBrush = (Brush)FindResource("BorderDivider"),
                BorderThickness = new Thickness(0.75),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 7)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel();
            string title = string.IsNullOrWhiteSpace(item.Reading) || item.Reading == item.Term
                ? item.Term
                : $"{item.Term} ({item.Reading})";
            left.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("TextPrimary")
            });
            left.Children.Add(new TextBlock
            {
                Text = item.Meaning,
                FontSize = 11.5,
                Foreground = (Brush)FindResource("TextSecondary"),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            grid.Children.Add(left);

            var right = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            string statText = item.IsForgotten
                ? "Chưa nhớ"
                : (item.WrongCount > 0 ? $"Sai {item.WrongCount} lần" : "Đến hạn");
            right.Children.Add(new Border
            {
                Background = (Brush)FindResource(item.IsForgotten ? "DangerBg" : "WarningBg"),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 6, 0),
                Child = new TextBlock
                {
                    Text = statText,
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource(item.IsForgotten ? "DangerFg" : "WarningFg")
                }
            });

            var speakBtn = new Button
            {
                Content = "🔊",
                Style = (Style)FindResource("MiniActionButtonStyle")
            };
            speakBtn.Click += (_, _) => JapaneseTtsService.SpeakAsync(string.IsNullOrWhiteSpace(item.Reading) ? item.Term : item.Reading);
            right.Children.Add(speakBtn);

            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
            card.Child = grid;
            WeakItemsPanel.Children.Add(card);
        }
    }

    private static string FormatTokens(long tokens) => tokens switch
    {
        >= 1_000_000 => $"{tokens / 1_000_000.0:0.##}M",
        >= 1_000 => $"{tokens / 1_000.0:0.#}K",
        _ => tokens.ToString()
    };
}
