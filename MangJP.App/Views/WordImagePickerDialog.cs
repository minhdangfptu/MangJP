using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;

namespace MangJP.App.Views;

public sealed class WordImagePickerDialog : Window
{
    private readonly WordImageService _imageService = new();
    private readonly AppSettings _settings;
    private readonly StudyItem _item;
    private readonly Action<AiTokenUsage>? _onAiUsage;

    private readonly TextBox _queryBox;
    private readonly TextBox _urlBox;
    private readonly TextBlock _statusText;
    private readonly WrapPanel _resultsPanel;
    private readonly Button _aiSearchBtn;
    private readonly Button _searchBtn;
    private readonly Image _previewImg;
    private readonly Border _previewBorder;

    public string SelectedImageUrl { get; private set; }
    public bool DidChange { get; private set; }

    public WordImagePickerDialog(
        Window? owner,
        AppSettings settings,
        StudyItem item,
        Action<AiTokenUsage>? onAiUsage = null)
    {
        Owner = owner;
        _settings = settings;
        _item = item;
        _onAiUsage = onAiUsage;
        SelectedImageUrl = item.ImageUrl ?? string.Empty;

        Title = $"🖼 Hình minh hoạ — {item.Term}";
        Width = 680;
        Height = 560;
        MinWidth = 560;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)FindResource("BgCard");
        Foreground = (Brush)FindResource("TextPrimary");

        var root = new Grid { Margin = new Thickness(18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Search bar
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Status + Current preview
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Results grid
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Manual URL + local file
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer buttons

        // Row 0: Search bar
        var searchGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _queryBox = new TextBox
        {
            Text = WordImageService.BuildFallbackKeyword(item.Term, item.Meaning),
            Style = (Style)FindResource("ModernTextBoxStyle"),
            Height = 36,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        _queryBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter) await RunSearchAsync(useAi: false);
        };
        Grid.SetColumn(_queryBox, 0);
        searchGrid.Children.Add(_queryBox);

        _searchBtn = new Button
        {
            Content = "🔍 Tìm ảnh",
            Style = (Style)FindResource("PrimaryButtonStyle"),
            Height = 36,
            Padding = new Thickness(14, 0, 14, 0),
            Margin = new Thickness(0, 0, 8, 0)
        };
        _searchBtn.Click += async (_, _) => await RunSearchAsync(useAi: false);
        Grid.SetColumn(_searchBtn, 1);
        searchGrid.Children.Add(_searchBtn);

        _aiSearchBtn = new Button
        {
            Content = "✨ AI gợi ý",
            Style = (Style)FindResource("GhostButtonStyle"),
            Height = 36,
            Padding = new Thickness(12, 0, 12, 0),
            ToolTip = "Chỉ bấm khi muốn AI gợi ý từ khóa tiếng Anh (tốn ít token)"
        };
        _aiSearchBtn.Click += async (_, _) => await RunSearchAsync(useAi: true);
        Grid.SetColumn(_aiSearchBtn, 2);
        searchGrid.Children.Add(_aiSearchBtn);

        Grid.SetRow(searchGrid, 0);
        root.Children.Add(searchGrid);

        // Row 1: Current preview + status
        var topInfo = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        topInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _statusText = new TextBlock
        {
            Text = "Bấm \"✨ AI gợi ý ảnh\" để AI tự chọn từ khóa tiếng Anh chuẩn và tìm ảnh minh hoạ miễn phí từ Wikipedia/Wikimedia.",
            FontSize = 12,
            Foreground = (Brush)FindResource("TextSecondary"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0)
        };
        Grid.SetColumn(_statusText, 0);
        topInfo.Children.Add(_statusText);

        _previewImg = new Image { Width = 78, Height = 58, Stretch = Stretch.Uniform };
        _previewBorder = new Border
        {
            Width = 84,
            Height = 64,
            CornerRadius = new CornerRadius(10),
            Background = (Brush)FindResource("BgInput"),
            BorderBrush = (Brush)FindResource("BorderSubtle"),
            BorderThickness = new Thickness(0.75),
            Child = _previewImg,
            Visibility = Visibility.Collapsed
        };
        Grid.SetColumn(_previewBorder, 1);
        topInfo.Children.Add(_previewBorder);

        Grid.SetRow(topInfo, 1);
        root.Children.Add(topInfo);

        // Row 2: Results grid
        _resultsPanel = new WrapPanel { Margin = new Thickness(2) };
        var scrollBorder = new Border
        {
            Background = (Brush)FindResource("BgInput"),
            BorderBrush = (Brush)FindResource("BorderSubtle"),
            BorderThickness = new Thickness(0.75),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 0, 10),
            Child = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _resultsPanel
            }
        };
        Grid.SetRow(scrollBorder, 2);
        root.Children.Add(scrollBorder);

        // Row 3: Manual URL + Local file button
        var manualGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        manualGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        manualGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _urlBox = new TextBox
        {
            Text = SelectedImageUrl,
            Style = (Style)FindResource("ModernTextBoxStyle"),
            Height = 34,
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = "Dán link ảnh https://... hoặc đường dẫn file ảnh trên máy",
            Margin = new Thickness(0, 0, 8, 0)
        };
        _urlBox.TextChanged += (_, _) =>
        {
            SelectedImageUrl = _urlBox.Text.Trim();
            UpdatePreview();
        };
        Grid.SetColumn(_urlBox, 0);
        manualGrid.Children.Add(_urlBox);

        var pickLocalBtn = new Button
        {
            Content = "📁 Chọn máy",
            Style = (Style)FindResource("GhostButtonStyle"),
            Height = 34,
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(0, 0, 6, 0)
        };
        pickLocalBtn.Click += (_, _) => PickLocalFile();
        Grid.SetColumn(pickLocalBtn, 1);
        manualGrid.Children.Add(pickLocalBtn);

        manualGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var pasteBtn = new Button
        {
            Content = "📋 Dán ảnh",
            Style = (Style)FindResource("GhostButtonStyle"),
            Height = 34,
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(0, 0, 6, 0),
            ToolTip = "Dán ảnh vừa copy từ Google Images (Ctrl+V)"
        };
        pasteBtn.Click += (_, _) => PasteClipboardImage();
        Grid.SetColumn(pasteBtn, 2);
        manualGrid.Children.Add(pasteBtn);

        manualGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var googleBtn = new Button
        {
            Content = "🌐 Tìm kiểu Soumatome",
            Style = (Style)FindResource("MiniActionButtonStyle"),
            Height = 34,
            Padding = new Thickness(10, 0, 10, 0),
            ToolTip = "Mở Google Images tìm tranh minh hoạ kiểu Irasutoya / Soumatome rồi chuột phải Copy ảnh → dán vào đây"
        };
        googleBtn.Click += (_, _) =>
        {
            string url = WordImageService.BuildGoogleSoumatomeSearchUrl(_item.Term, _queryBox.Text.Trim());
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        };
        Grid.SetColumn(googleBtn, 3);
        manualGrid.Children.Add(googleBtn);

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control && System.Windows.Clipboard.ContainsImage())
            {
                PasteClipboardImage();
                e.Handled = true;
            }
        };

        Grid.SetRow(manualGrid, 3);
        root.Children.Add(manualGrid);

        // Row 4: Footer buttons
        var footer = new Grid();
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var removeBtn = new Button
        {
            Content = "✕ Gỡ ảnh",
            Style = (Style)FindResource("GhostButtonStyle"),
            Height = 36,
            Padding = new Thickness(12, 0, 12, 0)
        };
        removeBtn.Click += (_, _) =>
        {
            SelectedImageUrl = string.Empty;
            DidChange = true;
            DialogResult = true;
            Close();
        };
        Grid.SetColumn(removeBtn, 0);
        footer.Children.Add(removeBtn);

        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
        var cancelBtn = new Button
        {
            Content = "Đóng",
            Style = (Style)FindResource("GhostButtonStyle"),
            Height = 36,
            Margin = new Thickness(0, 0, 8, 0)
        };
        cancelBtn.Click += (_, _) => Close();
        var saveBtn = new Button
        {
            Content = "Dùng ảnh này",
            Style = (Style)FindResource("PrimaryButtonStyle"),
            Height = 36,
            Padding = new Thickness(16, 0, 16, 0)
        };
        saveBtn.Click += (_, _) =>
        {
            SelectedImageUrl = _urlBox.Text.Trim();
            DidChange = true;
            DialogResult = true;
            Close();
        };
        rightBtns.Children.Add(cancelBtn);
        rightBtns.Children.Add(saveBtn);
        Grid.SetColumn(rightBtns, 2);
        footer.Children.Add(rightBtns);

        Grid.SetRow(footer, 4);
        root.Children.Add(footer);

        Content = root;
        UpdatePreview();

        // Search immediately with the Soumatome search bar query (no automatic AI token call!)
        Loaded += async (_, _) => await RunSearchAsync(useAi: false);
    }

    private void UpdatePreview()
    {
        var bmp = TryLoadBitmap(SelectedImageUrl);
        if (bmp != null)
        {
            _previewImg.Source = bmp;
            _previewBorder.Visibility = Visibility.Visible;
        }
        else
        {
            _previewImg.Source = null;
            _previewBorder.Visibility = Visibility.Collapsed;
        }
    }

    private void PasteClipboardImage()
    {
        if (!System.Windows.Clipboard.ContainsImage())
        {
            _statusText.Text = "Chưa có ảnh trong clipboard. Hãy chuột phải vào ảnh trên trình duyệt → Copy image rồi bấm Dán ảnh (Ctrl+V).";
            return;
        }
        try
        {
            var imgSrc = System.Windows.Clipboard.GetImage();
            if (imgSrc == null) return;
            string destPath = System.IO.Path.Combine(
                WordImageService.GetImagesDirectory(),
                $"{(string.IsNullOrWhiteSpace(_item.Id) ? Guid.NewGuid().ToString("N") : _item.Id)}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}.png");
            using (var fs = new System.IO.FileStream(destPath, System.IO.FileMode.Create))
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(imgSrc));
                encoder.Save(fs);
            }
            _urlBox.Text = destPath;
            SelectedImageUrl = destPath;
            _statusText.Text = "✅ Đã dán ảnh từ clipboard! Bấm \"Dùng ảnh này\" để gắn vào thẻ.";
        }
        catch (Exception ex)
        {
            _statusText.Text = $"❌ Lỗi dán ảnh: {ex.Message}";
        }
    }

    private void PickLocalFile()
    {
        var ofd = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Chọn hình minh hoạ cho thẻ",
            Filter = "Hình ảnh|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif"
        };
        if (ofd.ShowDialog(this) != true) return;

        try
        {
            string savedPath = WordImageService.SaveLocalImage(ofd.FileName, _item.Id);
            _urlBox.Text = savedPath;
            SelectedImageUrl = savedPath;
            _statusText.Text = "✅ Đã lưu ảnh vào máy. Bấm \"Dùng ảnh này\" để đính kèm vào thẻ.";
        }
        catch (Exception ex)
        {
            _statusText.Text = $"❌ Không đọc được ảnh: {ex.Message}";
        }
    }

    private async Task RunSearchAsync(bool useAi)
    {
        _aiSearchBtn.IsEnabled = false;
        _searchBtn.IsEnabled = false;
        _resultsPanel.Children.Clear();

        try
        {
            string query = _queryBox.Text.Trim();
            if (useAi)
            {
                _statusText.Text = "✨ AI đang gợi ý từ khóa minh hoạ tốt nhất...";
                var (suggested, usage) = await _imageService.SuggestSearchKeywordWithAiAsync(
                    _settings, _item.Term, _item.Reading, _item.Meaning);
                if (usage != null) _onAiUsage?.Invoke(usage);
                if (!string.IsNullOrWhiteSpace(suggested))
                {
                    query = suggested;
                    _queryBox.Text = suggested;
                }
            }

            _statusText.Text = $"🔍 Đang tìm ảnh trên mạng cho \"{query}\"...";
            var candidates = await _imageService.SearchWebImagesAsync(
                query,
                _item.Term,
                limit: 8,
                googleApiKey: _settings.GoogleSearchApiKey,
                googleSearchEngineId: _settings.GoogleSearchEngineId,
                pixabayApiKey: _settings.PixabayApiKey);

            if (candidates.Count == 0)
            {
                _statusText.Text = $"Không có ảnh phù hợp cho \"{query}\" trên kho miễn phí. Bấm \"🌐 Tìm kiểu Soumatome\" để lấy ảnh trên Google Images rồi dán (Ctrl+V) vào đây!";
                return;
            }

            _statusText.Text = $"Tìm thấy {candidates.Count} ảnh minh hoạ — bấm vào ảnh để chọn!";
            foreach (var c in candidates)
            {
                _resultsPanel.Children.Add(BuildCandidateTile(c));
            }
        }
        catch (Exception ex)
        {
            _statusText.Text = $"❌ Lỗi tìm ảnh: {ex.Message}";
        }
        finally
        {
            _aiSearchBtn.IsEnabled = true;
            _searchBtn.IsEnabled = true;
        }
    }

    private Border BuildCandidateTile(ImageCandidate candidate)
    {
        var img = new Image
        {
            Width = 132,
            Height = 92,
            Stretch = Stretch.UniformToFill,
            Margin = new Thickness(0, 0, 0, 4)
        };
        var bmp = TryLoadBitmap(candidate.ThumbnailUrl);
        if (bmp != null) img.Source = bmp;

        var title = new TextBlock
        {
            Text = candidate.Title,
            FontSize = 11,
            Foreground = (Brush)FindResource("TextSecondary"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 132,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        };

        var stack = new StackPanel();
        stack.Children.Add(new Border
        {
            Width = 132,
            Height = 92,
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            Background = (Brush)FindResource("BgCard"),
            Child = img
        });
        stack.Children.Add(title);

        var card = new Border
        {
            Width = 144,
            Margin = new Thickness(4),
            Padding = new Thickness(6),
            CornerRadius = new CornerRadius(10),
            Background = (Brush)FindResource("BgCard"),
            BorderBrush = (Brush)FindResource("BorderSubtle"),
            BorderThickness = new Thickness(1),
            Cursor = System.Windows.Input.Cursors.Hand,
            Child = stack
        };

        card.MouseEnter += (_, _) => card.BorderBrush = (Brush)FindResource("AccentPrimary");
        card.MouseLeave += (_, _) => card.BorderBrush = string.Equals(_urlBox.Text.Trim(), candidate.ThumbnailUrl, StringComparison.OrdinalIgnoreCase)
            ? (Brush)FindResource("AccentPrimary")
            : (Brush)FindResource("BorderSubtle");
        card.MouseLeftButtonUp += (_, _) =>
        {
            _urlBox.Text = candidate.ThumbnailUrl;
            SelectedImageUrl = candidate.ThumbnailUrl;
            _statusText.Text = $"✅ Đã chọn: {candidate.Title}. Bấm \"Dùng ảnh này\" để lưu.";
        };
        return card;
    }

    public static BitmapImage? TryLoadBitmap(string? pathOrUrl)
    {
        if (string.IsNullOrWhiteSpace(pathOrUrl)) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 420;
            bmp.UriSource = new Uri(pathOrUrl.Trim(), UriKind.Absolute);
            bmp.EndInit();
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
