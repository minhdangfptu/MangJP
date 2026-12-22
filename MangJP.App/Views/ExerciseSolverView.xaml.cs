using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Text.RegularExpressions;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Clipboard = System.Windows.Clipboard;
using Image = System.Windows.Controls.Image;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using Orientation = System.Windows.Controls.Orientation;
using UserControl = System.Windows.Controls.UserControl;

namespace MangJP.App.Views;

public partial class ExerciseSolverView : UserControl
{
    private readonly GeminiParserService _gemini = new();
    private readonly List<(byte[] Bytes, string MimeType, string Name)> _images = [];
    private string _lastSolutionText = string.Empty;
    private CancellationTokenSource? _cts;

    public Func<AppSettings>? GetSettings { get; set; }
    public Action<AiTokenUsage>? OnAiUsageRecorded { get; set; }
    public Action<string, bool>? ShowToast { get; set; }

    public ExerciseSolverView()
    {
        InitializeComponent();
        PreviewKeyDown += OnViewPreviewKeyDown;
    }

    private void OnViewPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (Clipboard.ContainsImage())
            {
                TryPasteImageFromClipboard();
                e.Handled = true;
            }
        }
    }

    private void OnInputPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (Clipboard.ContainsImage())
            {
                TryPasteImageFromClipboard();
                e.Handled = true;
            }
        }
    }

    private void OnPasteImageClick(object sender, RoutedEventArgs e)
    {
        if (!TryPasteImageFromClipboard())
            ShowToast?.Invoke("Clipboard chưa có ảnh. Hãy chụp màn hình (Win+Shift+S) rồi thử lại.", false);
    }

    private bool TryPasteImageFromClipboard()
    {
        try
        {
            if (!Clipboard.ContainsImage()) return false;
            var bmp = Clipboard.GetImage();
            if (bmp == null) return false;

            using var ms = new MemoryStream();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            encoder.Save(ms);

            _images.Add((ms.ToArray(), "image/png", $"Ảnh dán {_images.Count + 1}"));
            RenderImageStrip();
            ShowToast?.Invoke($"✅ Đã dán ảnh bài tập ({_images.Count} ảnh).", true);
            return true;
        }
        catch (Exception ex)
        {
            ShowToast?.Invoke($"Không thể dán ảnh: {ex.Message}", false);
            return false;
        }
    }

    private void OnPickImagesClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Chọn ảnh bài tập",
            Filter = "Ảnh (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp",
            Multiselect = true
        };
        if (dlg.ShowDialog() != true) return;

        int added = 0;
        foreach (string path in dlg.FileNames)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                string ext = Path.GetExtension(path).ToLowerInvariant();
                string mime = ext switch
                {
                    ".jpg" or ".jpeg" => "image/jpeg",
                    ".webp" => "image/webp",
                    ".bmp" => "image/bmp",
                    _ => "image/png"
                };
                _images.Add((bytes, mime, Path.GetFileName(path)));
                added++;
            }
            catch { }
        }

        if (added > 0)
        {
            RenderImageStrip();
            ShowToast?.Invoke($"✅ Đã thêm {added} ảnh bài tập.", true);
        }
    }

    private void RenderImageStrip()
    {
        SolverImagesPanel.Children.Clear();
        SolverImageCountText.Text = $"Ảnh đính kèm: {_images.Count} ảnh";

        for (int i = 0; i < _images.Count; i++)
        {
            int idx = i;
            var imgEntry = _images[i];

            var bmp = new BitmapImage();
            using (var ms = new MemoryStream(imgEntry.Bytes))
            {
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 140;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
            }

            var container = new Grid
            {
                Width = 74,
                Height = 74,
                Margin = new Thickness(0, 0, 8, 0)
            };

            var border = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(0.75),
                ClipToBounds = true,
                Child = new Image { Source = bmp, Stretch = System.Windows.Media.Stretch.UniformToFill }
            };
            border.SetResourceReference(Border.BorderBrushProperty, "BorderDivider");
            container.Children.Add(border);

            var rmBtn = new Button
            {
                Content = "✕",
                Width = 20,
                Height = 20,
                FontSize = 10,
                Padding = new Thickness(0),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 2, 0),
                Style = (Style)FindResource("MiniActionButtonStyle"),
                ToolTip = "Bỏ ảnh này"
            };
            rmBtn.Click += (_, _) =>
            {
                if (idx >= 0 && idx < _images.Count)
                {
                    _images.RemoveAt(idx);
                    RenderImageStrip();
                }
            };
            container.Children.Add(rmBtn);

            SolverImagesPanel.Children.Add(container);
        }
    }

    private void OnClearAllClick(object sender, RoutedEventArgs e)
    {
        SolverInputBox.Text = string.Empty;
        _images.Clear();
        RenderImageStrip();
    }

    private async void OnSolveClick(object sender, RoutedEventArgs e)
    {
        var settings = GetSettings?.Invoke() ?? new AppSettings();
        string rawText = SolverInputBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(rawText) && _images.Count == 0)
        {
            ShowToast?.Invoke("Hãy nhập/dán đề bài hoặc dán ảnh trước khi giải.", false);
            return;
        }

        string? focus = SolverFocusCombo.SelectedIndex > 0
            ? (SolverFocusCombo.SelectedItem as ComboBoxItem)?.Content?.ToString()
            : null;

        var imgPayload = _images.Select(x => (x.Bytes, x.MimeType)).ToList();

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        SolverRunBtn.IsEnabled = false;
        SolverCancelBtn.Visibility = Visibility.Visible;
        SolverProgressBar.Visibility = Visibility.Visible;
        SolverStatusText.Text = "⏳ Đang giải bài bằng AI...";

        try
        {
            var (ok, solution, error, usage) = await _gemini.SolveExerciseAsync(
                settings.GeminiApiKey,
                settings.GeminiModel,
                rawText,
                imgPayload,
                focus,
                ct);

            if (usage != null)
                OnAiUsageRecorded?.Invoke(usage);

            if (!ok)
            {
                SolverStatusText.Text = "❌ Không giải được";
                ShowToast?.Invoke(error ?? "AI không thể giải bài tập này.", false);
                return;
            }

            _lastSolutionText = solution;
            RenderFormattedSolution(solution);
            SolverEmptyState.Visibility = Visibility.Collapsed;
            SolverOutputBorder.Visibility = Visibility.Visible;
            SolverCopyBtn.IsEnabled = true;
            SolverClearOutputBtn.IsEnabled = true;
            SolverStatusText.Text = $"✅ Đã giải xong ({DateTime.Now:HH:mm})";
            ShowToast?.Invoke("✨ Đã giải xong bài tập!", true);
        }
        finally
        {
            SolverRunBtn.IsEnabled = true;
            SolverCancelBtn.Visibility = Visibility.Collapsed;
            SolverProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private void RenderFormattedSolution(string text)
    {
        var doc = new FlowDocument
        {
            PagePadding = new Thickness(0),
            FontFamily = new System.Windows.Media.FontFamily("Yu Gothic UI, Segoe UI"),
            FontSize = 13.5,
            LineHeight = 22
        };

        var lines = text.Replace("\r\n", "\n").Split('\n');
        var qRegex = new Regex(@"^(Câu|Bài)\s+\d+", RegexOptions.IgnoreCase);
        var sectionRegex = new Regex(@"^(I|II|III|IV|V|VI|\d+)\.\s+", RegexOptions.IgnoreCase);

        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            if (string.IsNullOrEmpty(line))
                continue;

            var p = new Paragraph { Margin = new Thickness(0, 0, 0, 4) };

            if (line.StartsWith("📌") || sectionRegex.IsMatch(line))
            {
                p.Margin = new Thickness(0, doc.Blocks.Count == 0 ? 0 : 12, 0, 5);
                var run = new Run(line) { FontSize = 14.5, FontWeight = FontWeights.Bold };
                run.SetResourceReference(TextElement.ForegroundProperty, "AccentPrimary");
                p.Inlines.Add(run);
            }
            else if (qRegex.IsMatch(line))
            {
                p.Margin = new Thickness(0, doc.Blocks.Count == 0 ? 0 : 10, 0, 3);
                var run = new Run(line) { FontSize = 14, FontWeight = FontWeights.Bold };
                run.SetResourceReference(TextElement.ForegroundProperty, "AccentSoftFg");
                p.Inlines.Add(run);
            }
            else if (Regex.IsMatch(line, @"^[-•]\s*(Đáp án đúng|Đáp án)\s*:", RegexOptions.IgnoreCase))
            {
                int colon = line.IndexOf(':');
                string label = line[..(colon + 1)].TrimStart('-', '•', ' ');
                string value = line[(colon + 1)..].Trim();

                p.Margin = new Thickness(6, 2, 0, 4);
                p.Padding = new Thickness(8, 3, 8, 3);
                p.SetResourceReference(Block.BackgroundProperty, "SuccessBg");

                var lblRun = new Run($"✓ {label} ") { FontWeight = FontWeights.Bold };
                lblRun.SetResourceReference(TextElement.ForegroundProperty, "SuccessFg");
                var valRun = new Run(value) { FontWeight = FontWeights.Bold };
                valRun.SetResourceReference(TextElement.ForegroundProperty, "SuccessFg");
                p.Inlines.Add(lblRun);
                p.Inlines.Add(valRun);
            }
            else if (Regex.IsMatch(line, @"^[-•]\s*(Đề bài|Đề|Dịch|Giải thích)\s*:", RegexOptions.IgnoreCase))
            {
                int colon = line.IndexOf(':');
                string label = line[..(colon + 1)].TrimStart('-', '•', ' ');
                string value = line[(colon + 1)..].Trim();

                p.Margin = new Thickness(6, 0, 0, 3);
                var lblRun = new Run($"• {label} ") { FontWeight = FontWeights.Bold };
                lblRun.SetResourceReference(TextElement.ForegroundProperty, "TextSecondary");
                var valRun = new Run(value);
                valRun.SetResourceReference(TextElement.ForegroundProperty, "TextPrimary");
                p.Inlines.Add(lblRun);
                p.Inlines.Add(valRun);
            }
            else
            {
                p.Margin = new Thickness(line.StartsWith("-") || line.StartsWith("•") || line.StartsWith("+") ? 8 : 0, 0, 0, 3);
                var run = new Run(line);
                run.SetResourceReference(TextElement.ForegroundProperty, "TextPrimary");
                p.Inlines.Add(run);
            }

            doc.Blocks.Add(p);
        }

        SolverOutputBox.Document = doc;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        SolverStatusText.Text = "Đã hủy.";
    }

    private void OnCopySolutionClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_lastSolutionText)) return;
        try
        {
            Clipboard.SetText(_lastSolutionText);
            ShowToast?.Invoke("📋 Đã sao chép lời giải!", true);
        }
        catch { }
    }

    private void OnClearSolutionClick(object sender, RoutedEventArgs e)
    {
        _lastSolutionText = string.Empty;
        SolverOutputBox.Document = new FlowDocument();
        SolverOutputBorder.Visibility = Visibility.Collapsed;
        SolverEmptyState.Visibility = Visibility.Visible;
        SolverCopyBtn.IsEnabled = false;
        SolverClearOutputBtn.IsEnabled = false;
        SolverStatusText.Text = string.Empty;
    }
}
