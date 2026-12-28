using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MangJP.App.Services;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;

namespace MangJP.App.Views;

public sealed class DeckDetailDialog : Window
{
    private readonly StudyDeck _deck;
    private readonly Func<List<StudyItem>> _getDeckItems;
    private readonly Func<AppSettings> _getSettings;
    private readonly Action<StudyItem> _onAddOrEditItem;
    private readonly Action<StudyItem> _onDeleteItem;
    private readonly Action<StudyItem> _onItemUpdated;
    private readonly Action<AiTokenUsage> _onAiUsage;
    private readonly Action<string, bool> _showToast;
    private readonly Action _onRequestAdd;

    private readonly TextBox _searchBox;
    private readonly TextBlock _summaryText;
    private readonly StackPanel _itemsPanel;
    private readonly Dictionary<string, Button> _filterButtons = new();
    private string _activeFilter = "All";

    public DeckDetailDialog(
        Window? owner,
        StudyDeck deck,
        Func<List<StudyItem>> getDeckItems,
        Func<AppSettings> getSettings,
        Action onRequestAdd,
        Action<StudyItem> onEditItem,
        Action<StudyItem> onDeleteItem,
        Action<StudyItem> onItemUpdated,
        Action<AiTokenUsage> onAiUsage,
        Action<string, bool> showToast)
    {
        Owner = owner;
        _deck = deck;
        _getDeckItems = getDeckItems;
        _getSettings = getSettings;
        _onRequestAdd = onRequestAdd;
        _onAddOrEditItem = onEditItem;
        _onDeleteItem = onDeleteItem;
        _onItemUpdated = onItemUpdated;
        _onAiUsage = onAiUsage;
        _showToast = showToast;

        Title = $"Chi tiết bộ thẻ — {deck.Title}";
        Width = 960;
        Height = 680;
        MinWidth = 700;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)FindResource("BgPrimary");
        Foreground = (Brush)FindResource("TextPrimary");

        var root = new Grid { Margin = new Thickness(18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Search + Filters
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Cards list

        // Header Card
        var headerCard = new Border
        {
            Background = (Brush)FindResource("BgCard"),
            BorderBrush = (Brush)FindResource("BorderDivider"),
            BorderThickness = new Thickness(0.75),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(18, 14, 18, 14),
            Margin = new Thickness(0, 0, 0, 12)
        };
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var headerInfo = new StackPanel();
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new TextBlock
        {
            Text = deck.Title,
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)FindResource("TextPrimary"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 600,
            VerticalAlignment = VerticalAlignment.Center
        });
        titleRow.Children.Add(new Border
        {
            Background = (Brush)FindResource("BgGhost"),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = deck.Category.ToDisplayName(),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("TextSecondary")
            }
        });
        headerInfo.Children.Add(titleRow);

        _summaryText = new TextBlock
        {
            FontSize = 12.5,
            Foreground = (Brush)FindResource("TextSecondary"),
            Margin = new Thickness(0, 4, 0, 0)
        };
        headerInfo.Children.Add(_summaryText);
        Grid.SetColumn(headerInfo, 0);
        headerGrid.Children.Add(headerInfo);

        var headerBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var addBtn = new Button
        {
            Content = "+ Thêm thẻ",
            Style = (Style)FindResource("PrimaryButtonStyle"),
            Height = 36,
            Padding = new Thickness(14, 0, 14, 0),
            Margin = new Thickness(0, 0, 8, 0)
        };
        addBtn.Click += (_, _) =>
        {
            _onRequestAdd();
            RefreshItems();
        };
        var closeBtn = new Button
        {
            Content = "Đóng",
            Style = (Style)FindResource("GhostButtonStyle"),
            Height = 36,
            Padding = new Thickness(14, 0, 14, 0)
        };
        closeBtn.Click += (_, _) => Close();
        headerBtns.Children.Add(addBtn);
        headerBtns.Children.Add(closeBtn);
        Grid.SetColumn(headerBtns, 1);
        headerGrid.Children.Add(headerBtns);
        headerCard.Child = headerGrid;
        Grid.SetRow(headerCard, 0);
        root.Children.Add(headerCard);

        // Search + Filter row
        var filterRow = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _searchBox = new TextBox
        {
            Style = (Style)FindResource("ModernTextBoxStyle"),
            Height = 36,
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = "Tìm từ tiếng Nhật, cách đọc, nghĩa hoặc ghi chú (hỗ trợ không dấu)",
            Margin = new Thickness(0, 0, 12, 0)
        };
        _searchBox.TextChanged += (_, _) => RefreshItems();
        Grid.SetColumn(_searchBox, 0);
        filterRow.Children.Add(_searchBox);

        var pills = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (key, label) in new[]
        {
            ("All", "Tất cả"),
            ("New", "Chưa học"),
            ("Learning", "Đang học"),
            ("Due", "Cần ôn lại"),
            ("Mastered", "Đã thuộc")
        })
        {
            var b = new Button
            {
                Content = label,
                Style = (Style)FindResource("MiniActionButtonStyle"),
                Height = 34,
                Padding = new Thickness(11, 0, 11, 0),
                Margin = new Thickness(0, 0, 6, 0),
                Tag = key
            };
            b.Click += (_, _) =>
            {
                _activeFilter = key;
                UpdateFilterStyles();
                RefreshItems();
            };
            _filterButtons[key] = b;
            pills.Children.Add(b);
        }
        Grid.SetColumn(pills, 1);
        filterRow.Children.Add(pills);
        Grid.SetRow(filterRow, 1);
        root.Children.Add(filterRow);

        // Items Scroll List
        _itemsPanel = new StackPanel { Margin = new Thickness(0, 0, 6, 6) };
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _itemsPanel
        };
        Grid.SetRow(scroll, 2);
        root.Children.Add(scroll);

        Content = root;
        UpdateFilterStyles();
        RefreshItems();
    }

    private void UpdateFilterStyles()
    {
        foreach (var (key, btn) in _filterButtons)
        {
            if (key == _activeFilter)
            {
                btn.SetResourceReference(BackgroundProperty, "AccentSoftBg");
                btn.SetResourceReference(ForegroundProperty, "AccentSoftFg");
                btn.SetResourceReference(BorderBrushProperty, "AccentPrimary");
                btn.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                btn.SetResourceReference(BackgroundProperty, "BgGhost");
                btn.SetResourceReference(ForegroundProperty, "TextSecondary");
                btn.SetResourceReference(BorderBrushProperty, "BorderSubtle");
                btn.FontWeight = FontWeights.Normal;
            }
        }
    }

    public void RefreshItems()
    {
        _itemsPanel.Children.Clear();
        var all = _getDeckItems();
        var now = DateTime.Now;
        int mastered = all.Count(i => i.Status == MasteryStatus.Mastered);
        int learning = all.Count(i => i.Status == MasteryStatus.Learning && !i.IsDueForReview(now));
        int due = all.Count(i => i.IsDueForReview(now));
        int fresh = all.Count(i => i.Status == MasteryStatus.New);
        int withImg = all.Count(i => !string.IsNullOrWhiteSpace(i.ImageUrl));
        _summaryText.Text =
            $"Tổng: {all.Count} thẻ  ·  Chưa học: {fresh}  ·  Đang học: {learning}  ·  Cần ôn: {due}  ·  Đã thuộc: {mastered}  ·  Có ảnh: {withImg}";

        string query = _searchBox.Text ?? string.Empty;
        var filtered = all.Where(i =>
        {
            bool matchFilter = _activeFilter switch
            {
                "New" => i.Status == MasteryStatus.New,
                "Learning" => i.Status == MasteryStatus.Learning && !i.IsDueForReview(now),
                "Due" => i.IsDueForReview(now),
                "Mastered" => i.Status == MasteryStatus.Mastered,
                _ => true
            };
            if (!matchFilter) return false;
            return VietnameseSearchHelper.MatchesQuery(query, i.Term, i.Reading, i.Meaning, i.ExampleJp, i.ExampleVi, i.Note);
        }).ToList();

        if (filtered.Count == 0)
        {
            _itemsPanel.Children.Add(new TextBlock
            {
                Text = "Không có thẻ nào khớp bộ lọc.",
                FontSize = 13,
                Foreground = (Brush)FindResource("TextMuted"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 28, 0, 0)
            });
            return;
        }

        for (int idx = 0; idx < filtered.Count; idx++)
        {
            var item = filtered[idx];
            _itemsPanel.Children.Add(BuildItemCard(idx + 1, item, now));
        }
    }

    private Border BuildItemCard(int index, StudyItem item, DateTime now)
    {
        var card = new Border
        {
            Background = (Brush)FindResource("BgCard"),
            BorderBrush = (Brush)FindResource("BorderDivider"),
            BorderThickness = new Thickness(0.75),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 0, 0, 8)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Index
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Optional thumbnail
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Details
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Actions

        // Index
        var idxText = new TextBlock
        {
            Text = index.ToString(),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("TextMuted"),
            Width = 28,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(idxText, 0);
        grid.Children.Add(idxText);

        // Optional thumbnail
        var bmp = WordImagePickerDialog.TryLoadBitmap(item.ImageUrl);
        if (bmp != null)
        {
            var imgBorder = new Border
            {
                Width = 68,
                Height = 52,
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true,
                Background = (Brush)FindResource("BgInput"),
                BorderBrush = (Brush)FindResource("BorderSubtle"),
                BorderThickness = new Thickness(0.5),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill }
            };
            Grid.SetColumn(imgBorder, 1);
            grid.Children.Add(imgBorder);
        }

        // Details
        var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        var topLine = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        topLine.Children.Add(new TextBlock
        {
            Text = item.Term,
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            FontFamily = new System.Windows.Media.FontFamily("Yu Gothic UI, Segoe UI"),
            Foreground = (Brush)FindResource("TextPrimary"),
            Margin = new Thickness(0, 0, 8, 0)
        });
        if (!string.IsNullOrWhiteSpace(item.Reading) && item.Reading != item.Term)
        {
            topLine.Children.Add(new TextBlock
            {
                Text = item.Reading,
                FontSize = 13.5,
                FontFamily = new System.Windows.Media.FontFamily("Yu Gothic UI, Segoe UI"),
                Foreground = (Brush)FindResource("AccentSoftFg"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            });
        }
        var (statusText, statusBg, statusFg) = GetStatusBadge(item, now);
        topLine.Children.Add(new Border
        {
            Background = (Brush)FindResource(statusBg),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 1, 7, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = statusText,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource(statusFg)
            }
        });
        details.Children.Add(topLine);

        details.Children.Add(new TextBlock
        {
            Text = item.Meaning,
            FontSize = 13.5,
            Foreground = (Brush)FindResource("TextPrimary"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0)
        });

        if (!string.IsNullOrWhiteSpace(item.ExampleJp))
        {
            details.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(item.ExampleVi)
                    ? item.ExampleJp
                    : $"{item.ExampleJp}  —  {item.ExampleVi}",
                FontSize = 12,
                Foreground = (Brush)FindResource("TextSecondary"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });
        }

        if (!string.IsNullOrWhiteSpace(item.Note))
        {
            details.Children.Add(new TextBlock
            {
                Text = $"💡 {item.Note}",
                FontSize = 11.5,
                FontStyle = FontStyles.Italic,
                Foreground = (Brush)FindResource("AccentSoftFg"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });
        }
        Grid.SetColumn(details, 2);
        grid.Children.Add(details);

        // Quick Actions
        var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var speakBtn = new Button { Content = "🔊", Style = (Style)FindResource("MiniActionButtonStyle"), Margin = new Thickness(0, 0, 5, 0), ToolTip = "Phát âm" };
        speakBtn.Click += (_, _) => JapaneseTtsService.SpeakAsync(JapaneseTtsService.GetSpeakableText(item.Term, item.Reading));

        var imgBtn = new Button
        {
            Content = string.IsNullOrWhiteSpace(item.ImageUrl) ? "🖼 Ảnh" : "🖼 Đổi",
            Style = (Style)FindResource("MiniActionButtonStyle"),
            Margin = new Thickness(0, 0, 5, 0),
            ToolTip = "Gắn / đổi hình minh hoạ bằng AI"
        };
        imgBtn.Click += (_, _) =>
        {
            var picker = new WordImagePickerDialog(this, _getSettings(), item, _onAiUsage);
            if (picker.ShowDialog() == true && picker.DidChange)
            {
                item.ImageUrl = picker.SelectedImageUrl;
                _onItemUpdated(item);
                RefreshItems();
                _showToast(string.IsNullOrWhiteSpace(item.ImageUrl) ? "Đã gỡ ảnh khỏi thẻ." : "✅ Đã gắn ảnh minh hoạ!", true);
            }
        };

        var editBtn = new Button { Content = "✎", Style = (Style)FindResource("MiniActionButtonStyle"), Margin = new Thickness(0, 0, 5, 0), ToolTip = "Sửa thẻ" };
        editBtn.Click += (_, _) =>
        {
            _onAddOrEditItem(item);
            RefreshItems();
        };

        var delBtn = new Button { Content = "🗑", Style = (Style)FindResource("MiniActionButtonStyle"), ToolTip = "Xóa thẻ" };
        delBtn.Click += (_, _) =>
        {
            _onDeleteItem(item);
            RefreshItems();
        };

        acts.Children.Add(speakBtn);
        acts.Children.Add(imgBtn);
        acts.Children.Add(editBtn);
        acts.Children.Add(delBtn);
        Grid.SetColumn(acts, 3);
        grid.Children.Add(acts);

        card.Child = grid;
        return card;
    }

    private static (string Label, string BgKey, string FgKey) GetStatusBadge(StudyItem item, DateTime now)
    {
        if (item.Status == MasteryStatus.Mastered && !item.IsDueForReview(now))
            return ("Đã thuộc", "SuccessBg", "SuccessFg");
        if (item.IsDueForReview(now))
            return (item.IsForgotten ? "Chưa nhớ" : "Cần ôn lại", "DangerBg", "DangerFg");
        if (item.Status == MasteryStatus.Learning)
            return ("Đang học", "AccentSoftBg", "AccentSoftFg");
        return ("Chưa học", "BgGhost", "TextMuted");
    }
}
