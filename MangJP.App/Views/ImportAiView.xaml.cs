using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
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
    private byte[]? _imageBytes;
    private string _imageMimeType = "image/png";

    public ObservableCollection<StudyItem> ParsedItems { get; } = [];
    public Array ItemTypes => Enum.GetValues(typeof(StudyItemType));

    public Func<AppSettings>? GetSettings { get; set; }
    public Action<string, List<StudyItem>>? OnDeckSaved { get; set; }
    public Action<string, bool>? ShowToast { get; set; }

    public ImportAiView()
    {
        InitializeComponent();
        ParsedItemsControl.ItemsSource = ParsedItems;
        DeckTitleBox.Text = $"Bài học {DateTime.Now:dd/MM/yyyy}";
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
            Title = "Chọn ảnh chứa từ vựng / ngữ pháp tiếng Nhật",
            Filter = "Ảnh (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp"
        };
        if (dlg.ShowDialog() == true)
        {
            LoadImageFile(dlg.FileName);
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
            LoadImageFile(files[0]);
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

    private void SetSelectedImage(byte[] bytes, string mime)
    {
        _imageBytes = bytes;
        _imageMimeType = mime;

        var bitmap = new BitmapImage();
        using (var ms = new MemoryStream(bytes))
        {
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = ms;
            bitmap.EndInit();
            bitmap.Freeze();
        }

        PreviewImage.Source = bitmap;
        PreviewImage.Visibility = Visibility.Visible;
        ImagePlaceholder.Visibility = Visibility.Collapsed;
        ClearImageBtn.Visibility = Visibility.Visible;
        ShowToast?.Invoke("Đã đính kèm ảnh để Gemini AI phân tích.", true);
    }

    private void OnClearImageClick(object sender, RoutedEventArgs e)
    {
        _imageBytes = null;
        PreviewImage.Source = null;
        PreviewImage.Visibility = Visibility.Collapsed;
        ImagePlaceholder.Visibility = Visibility.Visible;
        ClearImageBtn.Visibility = Visibility.Collapsed;
    }

    private async void OnParseGeminiClick(object sender, RoutedEventArgs e)
    {
        var settings = GetSettings?.Invoke() ?? new AppSettings();
        ParseGeminiBtn.IsEnabled = false;
        ParseOfflineBtn.IsEnabled = false;
        ParseStatusText.Text = "⏳ Gemini AI đang phân tích nội dung...";

        try
        {
            var result = await _parser.ParseAsync(
                settings.GeminiApiKey,
                settings.GeminiModel,
                InputTextBox.Text,
                _imageBytes,
                _imageMimeType);

            if (!result.Success)
            {
                ParseStatusText.Text = string.Empty;
                ShowToast?.Invoke(result.ErrorMessage ?? "Không phân tích được.", false);
                return;
            }

            ApplyParseResult(result);
            ParseStatusText.Text = $"✅ Đã tách được {result.Items.Count} mục!";
        }
        finally
        {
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
        ApplyParseResult(result);
        ParseStatusText.Text = $"⚡ Đã tách nhanh {result.Items.Count} mục!";
    }

    private void ApplyParseResult(GeminiParseResult result)
    {
        ParsedItems.Clear();
        foreach (var item in result.Items)
            ParsedItems.Add(item);

        if (!string.IsNullOrWhiteSpace(result.DeckTitle))
            DeckTitleBox.Text = result.DeckTitle;

        RefreshPreviewState();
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

        string title = string.IsNullOrWhiteSpace(DeckTitleBox.Text)
            ? $"Bài học {DateTime.Now:dd/MM/yyyy}"
            : DeckTitleBox.Text.Trim();

        OnDeckSaved?.Invoke(title, validItems);

        // Reset form
        ParsedItems.Clear();
        InputTextBox.Clear();
        OnClearImageClick(this, new RoutedEventArgs());
        ParseStatusText.Text = string.Empty;
        DeckTitleBox.Text = $"Bài học {DateTime.Now:dd/MM/yyyy}";
        RefreshPreviewState();
    }
}
