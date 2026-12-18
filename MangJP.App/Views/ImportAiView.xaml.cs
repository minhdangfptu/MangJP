using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using MangJP.App.Services;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Microsoft.Win32;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using UserControl = System.Windows.Controls.UserControl;

namespace MangJP.App.Views;

public partial class ImportAiView : UserControl
{
    private readonly GeminiParserService _parser = new();
    private readonly List<(byte[] Bytes, string MimeType)> _images = [];
    private List<StudyDeck> _existingDecks = [];
    private string? _selectedExistingDeckId;

    public ObservableCollection<StudyItem> ParsedItems { get; } = [];
    public Array ItemTypes => Enum.GetValues(typeof(StudyItemType));

    public Func<AppSettings>? GetSettings { get; set; }
    public Func<IEnumerable<StudyItem>>? GetExistingItems { get; set; }
    public Action<string?, string, DeckCategory, List<StudyItem>>? OnDeckSaved { get; set; }
    public Action<AiTokenUsage>? OnAiUsageRecorded { get; set; }
    public Action<string, bool>? ShowToast { get; set; }

    public ImportAiView()
    {
        InitializeComponent();
        ParsedItemsControl.ItemsSource = ParsedItems;
        DeckTitleBox.Text = $"Bài học {DateTime.Now:dd/MM/yyyy}";
        SetExistingDecks([]);
    }

    public void SetExistingDecks(List<StudyDeck> decks)
    {
        _existingDecks = decks.OrderByDescending(d => d.CreatedAt).ToList();
        if (_selectedExistingDeckId != null && _existingDecks.All(d => d.Id != _selectedExistingDeckId))
            _selectedExistingDeckId = null;

        UpdateSelectedDeckUi();
        RenderDeckDropdown();
    }

    private void OnToggleDeckPopupClick(object sender, RoutedEventArgs e)
    {
        DeckPickerPopup.IsOpen = !DeckPickerPopup.IsOpen;
        if (DeckPickerPopup.IsOpen)
        {
            DeckSearchBox.Text = string.Empty;
            RenderDeckDropdown();
            Dispatcher.BeginInvoke(() => DeckSearchBox.Focus());
        }
    }

    private void OnDeckSearchChanged(object sender, TextChangedEventArgs e) => RenderDeckDropdown();

    private void RenderDeckDropdown()
    {
        DeckDropdownList.Children.Clear();

        void AddOption(string? deckId, string title, string? subtitle = null)
        {
            bool isSelected = _selectedExistingDeckId == deckId;
            var btn = new System.Windows.Controls.Button
            {
                Cursor = System.Windows.Input.Cursors.Hand,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
                HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 2),
                BorderThickness = new Thickness(0)
            };

            // Build a clean left-aligned template with transparent default & subtle hover
            var template = new ControlTemplate(typeof(System.Windows.Controls.Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border), "Bd");
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            borderFactory.SetValue(Border.PaddingProperty, new Thickness(10, 7, 10, 7));
            borderFactory.SetResourceReference(Border.BackgroundProperty, isSelected ? "AccentSoftBg" : "BgCard");

            var presenterFactory = new FrameworkElementFactory(typeof(ContentPresenter));
            presenterFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Left);
            presenterFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(presenterFactory);
            template.VisualTree = borderFactory;

            if (!isSelected)
            {
                var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                var hoverSetter = new Setter(Border.BackgroundProperty, FindResource("BgCardHover")) { TargetName = "Bd" };
                hoverTrigger.Setters.Add(hoverSetter);
                template.Triggers.Add(hoverTrigger);
            }
            btn.Template = template;

            var stack = new StackPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
            var t = new TextBlock
            {
                Text = title,
                FontSize = 12.5,
                FontWeight = isSelected ? FontWeights.Bold : FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, isSelected ? "AccentSoftFg" : "TextPrimary");
            stack.Children.Add(t);

            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                var sub = new TextBlock
                {
                    Text = subtitle,
                    FontSize = 10.5,
                    Margin = new Thickness(0, 1, 0, 0),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left
                };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
                stack.Children.Add(sub);
            }

            btn.Content = stack;
            btn.Click += (_, _) =>
            {
                _selectedExistingDeckId = deckId;
                DeckPickerPopup.IsOpen = false;
                UpdateSelectedDeckUi();
                RenderDeckDropdown();
            };
            DeckDropdownList.Children.Add(btn);
        }

        AddOption(null, "➕ Tạo bộ từ mới");

        string query = DeckSearchBox.Text.Trim();
        var filtered = string.IsNullOrWhiteSpace(query)
            ? _existingDecks
            : _existingDecks.Where(d => VietnameseSearchHelper.MatchesQuery(query, d.Title)).ToList();

        foreach (var d in filtered)
            AddOption(d.Id, d.Title, $"Ngày tạo: {d.CreatedAt:dd/MM/yyyy}");

        if (filtered.Count == 0 && !string.IsNullOrWhiteSpace(query))
        {
            var empty = new TextBlock
            {
                Text = $"Không tìm thấy \"{query}\"",
                FontSize = 11.5,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 6)
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            DeckDropdownList.Children.Add(empty);
        }
    }

    private void UpdateSelectedDeckUi()
    {
        var selected = _selectedExistingDeckId == null
            ? null
            : _existingDecks.FirstOrDefault(d => d.Id == _selectedExistingDeckId);

        bool isNew = selected == null;
        TargetDeckLabel.Text = isNew ? "➕ Tạo bộ từ mới" : selected!.Title;
        DeckTitleBox.Visibility = isNew ? Visibility.Visible : Visibility.Collapsed;
        DeckCategoryCombo.Visibility = isNew ? Visibility.Visible : Visibility.Collapsed;
        UpdateSaveButtonLabel();
    }

    private void OnDeckTitleChanged(object sender, TextChangedEventArgs e) => UpdateSaveButtonLabel();

    private void UpdateSaveButtonLabel()
    {
        int count = ParsedItems.Count;
        var deck = _selectedExistingDeckId == null
            ? null
            : _existingDecks.FirstOrDefault(d => d.Id == _selectedExistingDeckId);
        if (deck != null)
            SaveDeckBtn.Content = $"💾 Thêm vào bộ \"{deck.Title}\" ({count} thẻ)";
        else
            SaveDeckBtn.Content = $"💾 Lưu thành bộ từ mới ({count} thẻ)";
    }

    public void LoadTextForAi(string text)
    {
        InputTextBox.Text = text;
        InputTextBox.Focus();
    }

    private void OnInputPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (System.Windows.Clipboard.ContainsImage() && !System.Windows.Clipboard.ContainsText())
            {
                LoadImageFromClipboard();
                e.Handled = true;
            }
        }
    }

    private void OnPasteImageClick(object sender, RoutedEventArgs e) => LoadImageFromClipboard();

    private void LoadImageFromClipboard()
    {
        if (!System.Windows.Clipboard.ContainsImage())
        {
            ShowToast?.Invoke("Clipboard hiện không có ảnh.", false);
            return;
        }

        var img = System.Windows.Clipboard.GetImage();
        if (img == null) return;

        using var ms = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(img));
        encoder.Save(ms);
        SetSelectedImage(ms.ToArray(), "image/png");
    }

    private void OnPickImageClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Chọn 1 hoặc nhiều ảnh chứa từ vựng / ngữ pháp tiếng Nhật",
            Filter = "Ảnh (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp",
            Multiselect = true
        };
        if (dlg.ShowDialog() == true)
        {
            foreach (var file in dlg.FileNames)
                LoadImageFile(file);
        }
    }

    private void OnFileDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = System.Windows.DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void OnFileDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            foreach (var f in files)
                LoadImageFile(f);
        }
    }

    private void LoadImageFile(string path)
    {
        try
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            string mime = ext switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                _ => "image/png"
            };
            byte[] bytes = File.ReadAllBytes(path);
            SetSelectedImage(bytes, mime);
        }
        catch (Exception ex)
        {
            ShowToast?.Invoke($"Không đọc được ảnh: {ex.Message}", false);
        }
    }

    private readonly List<BitmapImage> _imageThumbnails = [];

    private void SetSelectedImage(byte[] bytes, string mime)
    {
        var (optBytes, optMime) = ImageOptimizer.OptimizeForAi(bytes, mime);
        _images.Add((optBytes, optMime));

        var bitmap = new BitmapImage();
        using (var ms = new MemoryStream(optBytes))
        {
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = ms;
            bitmap.EndInit();
            bitmap.Freeze();
        }
        _imageThumbnails.Add(bitmap);

        RenderImageThumbnails();
        ShowToast?.Invoke($"Đã đính kèm {_images.Count} ảnh để Gemini AI phân tích.", true);
    }

    private void RenderImageThumbnails()
    {
        PreviewImagesPanel.Children.Clear();
        if (_images.Count == 0)
        {
            PreviewStripScroll.Visibility = Visibility.Collapsed;
            ImagePlaceholder.Visibility = Visibility.Visible;
            ClearImageBtn.Visibility = Visibility.Collapsed;
            ImageHeaderText.Text = "🖼 Ảnh chụp màn hình / Sách (hỗ trợ nhiều ảnh)";
            return;
        }

        PreviewStripScroll.Visibility = Visibility.Visible;
        ImagePlaceholder.Visibility = Visibility.Collapsed;
        ClearImageBtn.Visibility = Visibility.Visible;
        ImageHeaderText.Text = $"🖼 Đã chọn {_images.Count} ảnh (bấm Chọn ảnh để thêm)";

        for (int i = 0; i < _imageThumbnails.Count; i++)
        {
            int idx = i;
            var card = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(0.75),
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(3),
                Height = 86
            };
            card.SetResourceReference(Border.BackgroundProperty, "BgCard");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderSubtle");

            var grid = new Grid();
            var img = new System.Windows.Controls.Image
            {
                Source = _imageThumbnails[i],
                MaxWidth = 120,
                Height = 78,
                Stretch = System.Windows.Media.Stretch.Uniform
            };
            grid.Children.Add(img);

            var removeBtn = new System.Windows.Controls.Button
            {
                Content = "✕",
                Width = 18,
                Height = 18,
                FontSize = 10,
                Padding = new Thickness(0),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Cursor = System.Windows.Input.Cursors.Hand,
                Style = (Style)FindResource("MiniActionButtonStyle"),
                ToolTip = $"Xóa ảnh {i + 1}"
            };
            removeBtn.Click += (_, _) =>
            {
                if (idx >= 0 && idx < _images.Count)
                {
                    _images.RemoveAt(idx);
                    _imageThumbnails.RemoveAt(idx);
                    RenderImageThumbnails();
                }
            };
            grid.Children.Add(removeBtn);

            card.Child = grid;
            PreviewImagesPanel.Children.Add(card);
        }
    }

    private void OnClearImageClick(object sender, RoutedEventArgs e)
    {
        _images.Clear();
        _imageThumbnails.Clear();
        RenderImageThumbnails();
    }

    private async void OnParseGeminiClick(object sender, RoutedEventArgs e)
    {
        var settings = GetSettings?.Invoke() ?? new AppSettings();
        ParseGeminiBtn.IsEnabled = false;
        ParseOfflineBtn.IsEnabled = false;
        ImportProgressBar.Visibility = Visibility.Visible;
        ParseStatusText.Text = "⏳ Gemini AI đang phân tích nội dung...";

        try
        {
            bool compactMode = AiCompactModeCheck?.IsChecked == true;
            var result = await _parser.ParseAsync(
                settings.GeminiApiKey,
                settings.GeminiModel,
                InputTextBox.Text,
                _images,
                compactMode: compactMode);

            if (result.Usage != null)
                OnAiUsageRecorded?.Invoke(result.Usage);

            if (!result.Success)
            {
                ParseStatusText.Text = $"⚠ {result.ErrorMessage ?? "Không phân tích được."}";
                ShowToast?.Invoke(result.ErrorMessage ?? "Không phân tích được.", false);
                return;
            }

            var (newCount, dupCount) = ApplyParseResult(result);
            string tokenBadge = result.Usage != null
                ? $" · ✨ Dùng {result.Usage.TotalTokens:N0} điểm AI (Gửi {result.Usage.PromptTokens:N0} · Trả về {result.Usage.OutputTokens:N0})"
                : string.Empty;
            ParseStatusText.Text = dupCount > 0
                ? $"✅ {newCount} từ mới · ⚠ {dupCount} từ trùng (tô vàng){tokenBadge}"
                : $"✅ Đã tách được {newCount} mục!{tokenBadge}";
        }
        finally
        {
            ImportProgressBar.Visibility = Visibility.Collapsed;
            ParseGeminiBtn.IsEnabled = true;
            ParseOfflineBtn.IsEnabled = true;
        }
    }

    private void OnParseOfflineClick(object sender, RoutedEventArgs e)
    {
        var result = GeminiParserService.ParseOfflineText(InputTextBox.Text);
        if (!result.Success)
        {
            ShowToast?.Invoke(result.ErrorMessage ?? "Không tách được dữ liệu.", false);
            return;
        }
        var (newCount, dupCount) = ApplyParseResult(result);
        ParseStatusText.Text = dupCount > 0
            ? $"⚡ {newCount} từ mới · ⚠ {dupCount} từ trùng (tô vàng)"
            : $"⚡ Đã tách nhanh {newCount} mục!";
    }

    private (int NewCount, int DupCount) ApplyParseResult(GeminiParseResult result)
    {
        var existing = GetExistingItems?.Invoke() ?? [];
        var (newCount, dupCount) = StudyItemDeduplicator.MarkDuplicates(result.Items, existing, _existingDecks);

        ParsedItems.Clear();
        foreach (var item in result.Items)
            ParsedItems.Add(item);

        if (!string.IsNullOrWhiteSpace(result.DeckTitle))
            DeckTitleBox.Text = result.DeckTitle;

        RefreshPreviewState();
        if (dupCount > 0)
        {
            ShowToast?.Invoke($"⚠ Phát hiện {dupCount} từ trùng đã có trong thư viện (được tô vàng để bạn kiểm tra/bỏ).", false);
        }
        return (newCount, dupCount);
    }

    private void OnRemoveDuplicatesClick(object sender, RoutedEventArgs e)
    {
        var toRemove = ParsedItems.Where(x => x.IsDuplicate).ToList();
        if (toRemove.Count == 0) return;
        foreach (var item in toRemove)
            ParsedItems.Remove(item);
        RefreshPreviewState();
        ShowToast?.Invoke($"🧹 Đã bỏ {toRemove.Count} từ trùng khỏi danh sách.", true);
    }

    private void OnAddManualRowClick(object sender, RoutedEventArgs e)
    {
        ParsedItems.Add(new StudyItem { Type = StudyItemType.Vocabulary });
        RefreshPreviewState();
    }

    private void OnRemoveParsedItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is StudyItem item)
        {
            ParsedItems.Remove(item);
            RefreshPreviewState();
        }
    }

    private void RefreshPreviewState()
    {
        bool hasItems = ParsedItems.Count > 0;
        EmptyPreviewText.Visibility = hasItems ? Visibility.Collapsed : Visibility.Visible;
        SaveDeckBtn.IsEnabled = hasItems;
        int dupCount = ParsedItems.Count(x => x.IsDuplicate);
        RemoveDuplicatesBtn.Visibility = dupCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        RemoveDuplicatesBtn.Content = $"🧹 Bỏ từ trùng ({dupCount})";
        UpdateSaveButtonLabel();
        ParsedItemsControl.Items.Refresh();
    }

    private void OnRowToHiraClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is StudyItem item)
        {
            item.Term = JapaneseKanaConverter.ToHiragana(item.Term);
            item.Reading = JapaneseKanaConverter.ToHiragana(string.IsNullOrWhiteSpace(item.Reading) ? item.Term : item.Reading);
            RefreshPreviewState();
        }
    }

    private void OnRowToKataClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is StudyItem item)
        {
            item.Term = JapaneseKanaConverter.ToKatakana(item.Term);
            if (!string.IsNullOrWhiteSpace(item.Reading))
                item.Reading = JapaneseKanaConverter.ToHiragana(item.Reading);
            RefreshPreviewState();
        }
    }

    private async void OnRowToKanjiClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is StudyItem item)
        {
            await ConvertItemsToKanjiAsync([item]);
        }
    }

    private void OnAllToHiraClick(object sender, RoutedEventArgs e)
    {
        if (ParsedItems.Count == 0 && !string.IsNullOrWhiteSpace(InputTextBox.Text))
        {
            InputTextBox.Text = JapaneseKanaConverter.ToHiragana(InputTextBox.Text);
            ShowToast?.Invoke("Đã chuyển ô nhập sang Hiragana.", true);
            return;
        }

        foreach (var item in ParsedItems)
        {
            item.Term = JapaneseKanaConverter.ToHiragana(item.Term);
            item.Reading = JapaneseKanaConverter.ToHiragana(string.IsNullOrWhiteSpace(item.Reading) ? item.Term : item.Reading);
        }
        RefreshPreviewState();
        ShowToast?.Invoke("Đã chuyển toàn bộ sang Hiragana.", true);
    }

    private void OnAllToKataClick(object sender, RoutedEventArgs e)
    {
        if (ParsedItems.Count == 0 && !string.IsNullOrWhiteSpace(InputTextBox.Text))
        {
            InputTextBox.Text = JapaneseKanaConverter.ToKatakana(InputTextBox.Text);
            ShowToast?.Invoke("Đã chuyển ô nhập sang Katakana.", true);
            return;
        }

        foreach (var item in ParsedItems)
        {
            item.Term = JapaneseKanaConverter.ToKatakana(item.Term);
            if (!string.IsNullOrWhiteSpace(item.Reading))
                item.Reading = JapaneseKanaConverter.ToHiragana(item.Reading);
        }
        RefreshPreviewState();
        ShowToast?.Invoke("Đã chuyển toàn bộ sang Katakana.", true);
    }

    private async void OnAllToKanjiClick(object sender, RoutedEventArgs e)
    {
        if (ParsedItems.Count == 0)
        {
            ShowToast?.Invoke("Hãy thêm hoặc tách thẻ trước khi chuyển sang Kanji.", false);
            return;
        }
        await ConvertItemsToKanjiAsync(ParsedItems.ToList());
    }

    private async Task ConvertItemsToKanjiAsync(List<StudyItem> targets)
    {
        var settings = GetSettings?.Invoke() ?? new AppSettings();
        AllToKanjiBtn.IsEnabled = false;
        ParseStatusText.Text = "⏳ Gemini AI đang chuyển sang Kanji...";

        try
        {
            var result = await _parser.ConvertToKanjiAsync(settings.GeminiApiKey, settings.GeminiModel, targets);
            if (result.Usage != null)
                OnAiUsageRecorded?.Invoke(result.Usage);
            if (!result.Success)
            {
                ParseStatusText.Text = string.Empty;
                ShowToast?.Invoke(result.ErrorMessage ?? "Không chuyển được sang Kanji.", false);
                return;
            }

            for (int i = 0; i < Math.Min(targets.Count, result.Items.Count); i++)
            {
                if (!string.IsNullOrWhiteSpace(result.Items[i].Term))
                    targets[i].Term = result.Items[i].Term;
                if (!string.IsNullOrWhiteSpace(result.Items[i].Reading))
                    targets[i].Reading = result.Items[i].Reading;
                if (string.IsNullOrWhiteSpace(targets[i].Meaning) && !string.IsNullOrWhiteSpace(result.Items[i].Meaning))
                    targets[i].Meaning = result.Items[i].Meaning;
            }

            RefreshPreviewState();
            ParseStatusText.Text = "✅ Đã chuyển sang Kanji!";
        }
        finally
        {
            AllToKanjiBtn.IsEnabled = true;
        }
    }

    private void OnSaveDeckClick(object sender, RoutedEventArgs e)
    {
        var validItems = ParsedItems
            .Where(i => !string.IsNullOrWhiteSpace(i.Term) || !string.IsNullOrWhiteSpace(i.Meaning))
            .ToList();

        if (validItems.Count == 0)
        {
            ShowToast?.Invoke("Cần ít nhất 1 thẻ có nội dung để lưu.", false);
            return;
        }

        string? existingDeckId = _selectedExistingDeckId;
        string title = string.IsNullOrWhiteSpace(DeckTitleBox.Text)
            ? $"Bài học {DateTime.Now:dd/MM/yyyy}"
            : DeckTitleBox.Text.Trim();
        var category = DeckCategoryCombo.SelectedIndex is >= 0 and <= 3
            ? (DeckCategory)DeckCategoryCombo.SelectedIndex
            : DeckCategory.Vocabulary;

        OnDeckSaved?.Invoke(existingDeckId, title, category, validItems);

        // Reset form
        ParsedItems.Clear();
        InputTextBox.Clear();
        OnClearImageClick(this, new RoutedEventArgs());
        ParseStatusText.Text = string.Empty;
        DeckTitleBox.Text = $"Bài học {DateTime.Now:dd/MM/yyyy}";
        DeckCategoryCombo.SelectedIndex = 0;
        RefreshPreviewState();
    }
}
