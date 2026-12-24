using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MangJP.App.Services;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using ContextMenu = System.Windows.Controls.ContextMenu;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MenuItem = System.Windows.Controls.MenuItem;
using UserControl = System.Windows.Controls.UserControl;

namespace MangJP.App.Views;

public partial class LessonNotesView : UserControl
{
    private readonly GeminiParserService _gemini = new();
    private List<LessonNote> _notes = [];
    private LessonNote? _current;

    public Func<AppSettings>? GetSettings { get; set; }
    public Action<LessonNote>? OnSaveNoteRequested { get; set; }
    public Action<LessonNote>? OnDeleteNoteRequested { get; set; }
    public Action<string>? OnSendTextToAiRequested { get; set; }
    public Action<string>? OnLookupDictionaryRequested { get; set; }
    public Action<AiTokenUsage>? OnAiUsageRecorded { get; set; }
    public Action<string, bool>? ShowToast { get; set; }

    public LessonNotesView()
    {
        InitializeComponent();
        SetupRichEditorContextMenu();
    }

    private void SetupRichEditorContextMenu()
    {
        var menu = new ContextMenu();
        var lookupItem = new MenuItem { Header = "📖 Tra từ đang chọn trong Từ điển" };
        lookupItem.Click += (_, _) =>
        {
            string selected = NoteRichBox.Selection.Text.Trim();
            if (string.IsNullOrWhiteSpace(selected))
            {
                ShowToast?.Invoke("Hãy bôi đen 1 từ tiếng Nhật trước khi tra.", false);
                return;
            }
            OnLookupDictionaryRequested?.Invoke(selected);
        };
        var aiItem = new MenuItem { Header = "✨ Gửi đoạn đang chọn sang Nhập AI" };
        aiItem.Click += (_, _) =>
        {
            string selected = NoteRichBox.Selection.Text.Trim();
            if (!string.IsNullOrWhiteSpace(selected))
                OnSendTextToAiRequested?.Invoke(selected);
        };
        menu.Items.Add(lookupItem);
        menu.Items.Add(aiItem);
        NoteRichBox.ContextMenu = menu;
    }

    public void LoadNotes(List<LessonNote> notes)
    {
        _notes = notes;
        if (_current == null || _notes.All(n => n.Id != _current.Id))
        {
            _current = _notes.OrderByDescending(n => n.StudyDate).FirstOrDefault();
        }
        RenderList();
        BindCurrentToEditor();
    }

    public void SelectNote(LessonNote note)
    {
        _current = note;
        RenderList();
        BindCurrentToEditor();
    }

    private void RenderList()
    {
        NotesListPanel.Children.Clear();
        string query = NoteSearchBox.Text;

        var filtered = _notes
            .Where(n => VietnameseSearchHelper.MatchesQuery(query, n.Title, n.ContentPlainText, n.Homework, n.NextSessionPlan))
            .OrderByDescending(n => n.StudyDate)
            .ThenByDescending(n => n.UpdatedAt)
            .ToList();

        if (filtered.Count == 0)
        {
            NotesListPanel.Children.Add(new TextBlock
            {
                Text = "Chưa có bài ghi chép nào.\nBấm '+ Bài mới' để bắt đầu!",
                Foreground = (Brush)FindResource("TextMuted"),
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 14, 4, 0)
            });
            return;
        }

        foreach (var note in filtered)
        {
            bool selected = _current?.Id == note.Id;
            var card = new Border
            {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 0, 0, 8),
                BorderThickness = new Thickness(0.75),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            card.SetResourceReference(BackgroundProperty, selected ? "AccentSoftBg" : "BgSubCard");
            card.SetResourceReference(BorderBrushProperty, selected ? "AccentPrimary" : "BorderDivider");

            card.MouseLeftButtonUp += (_, _) =>
            {
                _current = note;
                RenderList();
                BindCurrentToEditor();
            };

            var stack = new StackPanel();
            var top = new Grid();
            var dateText = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(note.StudyTime)
                    ? $"📅 {note.StudyDate:dd/MM/yyyy}"
                    : $"📅 {note.StudyDate:dd/MM/yyyy} · {note.StudyTime}",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold
            };
            dateText.SetResourceReference(ForegroundProperty, selected ? "AccentSoftFg" : "TextMuted");
            top.Children.Add(dateText);

            int ytCount = new[] { note.YoutubeLink1, note.YoutubeLink2, note.YoutubeLink3 }.Count(s => !string.IsNullOrWhiteSpace(s));
            if (ytCount > 0)
            {
                var ytBadge = new TextBlock
                {
                    Text = $"▶ {ytCount}",
                    FontSize = 10.5,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right
                };
                ytBadge.SetResourceReference(ForegroundProperty, "DangerFg");
                top.Children.Add(ytBadge);
            }
            stack.Children.Add(top);

            var title = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(note.Title) ? "(Chưa đặt tên bài)" : note.Title,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 0)
            };
            title.SetResourceReference(ForegroundProperty, "TextPrimary");
            stack.Children.Add(title);

            if (!string.IsNullOrWhiteSpace(note.Homework))
            {
                var hw = new TextBlock
                {
                    Text = $"📝 BTVN: {note.Homework}",
                    FontSize = 11,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 3, 0, 0)
                };
                hw.SetResourceReference(ForegroundProperty, "TextSecondary");
                stack.Children.Add(hw);
            }

            card.Child = stack;
            NotesListPanel.Children.Add(card);
        }
    }

    private void BindCurrentToEditor()
    {
        if (_current == null)
        {
            TitleBox.Text = string.Empty;
            StudyDatePicker.SelectedDate = DateTime.Today;
            StudyTimeBox.Text = string.Empty;
            Yt1Box.Text = string.Empty;
            Yt2Box.Text = string.Empty;
            Yt3Box.Text = string.Empty;
            PrepBox.Text = string.Empty;
            HomeworkBox.Text = string.Empty;
            NextPlanBox.Text = string.Empty;
            NoteRichBox.Document = new FlowDocument();
            UpdateRichHintVisibility();
            return;
        }

        TitleBox.Text = _current.Title;
        StudyDatePicker.SelectedDate = _current.StudyDate;
        StudyTimeBox.Text = _current.StudyTime;
        Yt1Box.Text = _current.YoutubeLink1;
        Yt2Box.Text = _current.YoutubeLink2;
        Yt3Box.Text = _current.YoutubeLink3;
        PrepBox.Text = _current.PreparationMaterials;
        HomeworkBox.Text = _current.Homework;
        NextPlanBox.Text = _current.NextSessionPlan;

        LoadDocumentFromNote(_current);
        UpdateRichHintVisibility();
    }

    public void RefreshThemeColors()
    {
        if (NoteRichBox?.Document != null)
        {
            NormalizeNeutralForegrounds(NoteRichBox.Document);
        }
    }

    private static bool IsNeutralThemeColor(Color c)
    {
        if (c.A < 200) return false;
        int max = Math.Max(c.R, Math.Max(c.G, c.B));
        int min = Math.Min(c.R, Math.Min(c.G, c.B));
        // Neutral grayscale / slate text (white, off-white, black, dark slate)
        // Explicit accent colors (red #F43F5E, amber #F59E0B, blue #3B82F6, green #10B981) have chroma > 100
        return (max - min) <= 45 && (max <= 105 || min >= 180);
    }

    private static bool HasVisibleHighlight(DependencyObject obj)
    {
        if (obj.ReadLocalValue(TextElement.BackgroundProperty) is SolidColorBrush bg)
        {
            return bg.Color.A > 20 && !(bg.Color.R == 0 && bg.Color.G == 0 && bg.Color.B == 0 && bg.Color.A == 0);
        }
        return false;
    }

    private static void ClearIfNeutralForeground(DependencyObject obj, bool parentHighlighted)
    {
        bool highlighted = parentHighlighted || HasVisibleHighlight(obj);
        if (!highlighted && obj.ReadLocalValue(TextElement.ForegroundProperty) is SolidColorBrush fg && IsNeutralThemeColor(fg.Color))
        {
            obj.ClearValue(TextElement.ForegroundProperty);
        }
    }

    private static void NormalizeNeutralForegrounds(FlowDocument doc)
    {
        doc.ClearValue(TextElement.ForegroundProperty);
        foreach (var block in doc.Blocks)
        {
            NormalizeBlock(block, false);
        }
    }

    private static void NormalizeBlock(Block block, bool parentHighlighted)
    {
        bool highlighted = parentHighlighted || HasVisibleHighlight(block);
        ClearIfNeutralForeground(block, parentHighlighted);

        switch (block)
        {
            case Paragraph p:
                foreach (var inline in p.Inlines)
                    NormalizeInline(inline, highlighted);
                break;
            case Section s:
                foreach (var child in s.Blocks)
                    NormalizeBlock(child, highlighted);
                break;
            case List list:
                foreach (var item in list.ListItems)
                {
                    bool itemHl = highlighted || HasVisibleHighlight(item);
                    ClearIfNeutralForeground(item, highlighted);
                    foreach (var child in item.Blocks)
                        NormalizeBlock(child, itemHl);
                }
                break;
            case Table table:
                foreach (var rg in table.RowGroups)
                {
                    foreach (var row in rg.Rows)
                    {
                        foreach (var cell in row.Cells)
                        {
                            bool cellHl = highlighted || HasVisibleHighlight(cell);
                            ClearIfNeutralForeground(cell, highlighted);
                            foreach (var child in cell.Blocks)
                                NormalizeBlock(child, cellHl);
                        }
                    }
                }
                break;
        }
    }

    private static void NormalizeInline(Inline inline, bool parentHighlighted)
    {
        bool highlighted = parentHighlighted || HasVisibleHighlight(inline);
        ClearIfNeutralForeground(inline, parentHighlighted);
        if (inline is Span span)
        {
            foreach (var child in span.Inlines)
                NormalizeInline(child, highlighted);
        }
    }

    private static string StripBakedNeutralForegroundsFromXaml(string xaml)
    {
        return Regex.Replace(xaml, """\s+Foreground="#([0-9A-Fa-f]{6,8})"(?=[\s/>])""", m =>
        {
            var hex = m.Groups[1].Value;
            try
            {
                var c = (Color)ColorConverter.ConvertFromString("#" + hex);
                if (IsNeutralThemeColor(c)) return string.Empty;
            }
            catch { }
            return m.Value;
        });
    }

    private void LoadDocumentFromNote(LessonNote note)
    {
        if (!string.IsNullOrWhiteSpace(note.ContentXaml))
        {
            var raw = note.ContentXaml.Trim();
            // 1. Try TextRange System.Windows.DataFormats.Xaml (handles <Section>...</Section> with bold, underline, color, bullets, tables)
            try
            {
                var doc = new FlowDocument();
                var range = new TextRange(doc.ContentStart, doc.ContentEnd);
                using var ms = new MemoryStream(Encoding.UTF8.GetBytes(raw));
                if (raw.StartsWith("<Section", StringComparison.OrdinalIgnoreCase))
                {
                    range.Load(ms, System.Windows.DataFormats.Xaml);
                    NormalizeNeutralForegrounds(doc);
                    NoteRichBox.Document = doc;
                    return;
                }
            }
            catch
            {
                // Try FlowDocument XamlReader fallback below
            }

            // 2. Backwards compatibility: existing notes saved with XamlWriter.Save (<FlowDocument>...)
            try
            {
                using var ms = new MemoryStream(Encoding.UTF8.GetBytes(raw));
                if (XamlReader.Load(ms) is FlowDocument doc)
                {
                    NormalizeNeutralForegrounds(doc);
                    NoteRichBox.Document = doc;
                    return;
                }
            }
            catch
            {
                // Fallback to plain text
            }
        }

        var fallback = new FlowDocument();
        if (!string.IsNullOrWhiteSpace(note.ContentPlainText))
            fallback.Blocks.Add(new Paragraph(new Run(note.ContentPlainText)));
        NoteRichBox.Document = fallback;
    }

    private void OnNewNoteClick(object sender, RoutedEventArgs e)
    {
        var fresh = new LessonNote
        {
            StudyDate = DateTime.Today,
            StudyTime = $"{DateTime.Now:HH:mm}",
            Title = $"Bài học {DateTime.Now:dd/MM/yyyy}"
        };
        _current = fresh;
        OnSaveNoteRequested?.Invoke(fresh);
        RenderList();
        BindCurrentToEditor();
        TitleBox.Focus();
        TitleBox.SelectAll();
    }

    private void OnSaveNoteClick(object sender, RoutedEventArgs e)
    {
        string previewTitle = string.IsNullOrWhiteSpace(TitleBox.Text) ? $"Bài học {DateTime.Now:dd/MM}" : TitleBox.Text.Trim();
        bool confirmed = ConfirmDialog.Show(
            Window.GetWindow(this),
            "💾 Xác nhận lưu bài học",
            $"Bạn có chắc muốn lưu ghi chép \"{previewTitle}\"?",
            "Lưu bài");
        if (!confirmed) return;

        _current ??= new LessonNote();
        _current.Title = previewTitle;
        _current.StudyDate = StudyDatePicker.SelectedDate ?? DateTime.Today;
        _current.StudyTime = StudyTimeBox.Text.Trim();
        _current.YoutubeLink1 = Yt1Box.Text.Trim();
        _current.YoutubeLink2 = Yt2Box.Text.Trim();
        _current.YoutubeLink3 = Yt3Box.Text.Trim();
        _current.PreparationMaterials = PrepBox.Text.Trim();
        _current.Homework = HomeworkBox.Text.Trim();
        _current.NextSessionPlan = NextPlanBox.Text.Trim();
        NormalizeNeutralForegrounds(NoteRichBox.Document);
        try
        {
            var range = new TextRange(NoteRichBox.Document.ContentStart, NoteRichBox.Document.ContentEnd);
            using var ms = new MemoryStream();
            range.Save(ms, System.Windows.DataFormats.Xaml);
            _current.ContentXaml = StripBakedNeutralForegroundsFromXaml(Encoding.UTF8.GetString(ms.ToArray()));
        }
        catch
        {
            _current.ContentXaml = StripBakedNeutralForegroundsFromXaml(XamlWriter.Save(NoteRichBox.Document));
        }
        _current.ContentPlainText = new TextRange(NoteRichBox.Document.ContentStart, NoteRichBox.Document.ContentEnd).Text.Trim();
        _current.UpdatedAt = DateTime.Now;

        OnSaveNoteRequested?.Invoke(_current);
        RenderList();
    }

    private void OnDeleteNoteClick(object sender, RoutedEventArgs e)
    {
        if (_current == null) return;
        string noteName = string.IsNullOrWhiteSpace(_current.Title) ? "(Chưa đặt tên)" : _current.Title;
        bool confirmed = ConfirmDialog.Show(
            Window.GetWindow(this),
            "🗑 Xác nhận xóa bài học",
            $"Bạn có chắc muốn xóa bài học \"{noteName}\"? Hành động này không thể hoàn tác.",
            "Xóa bài");
        if (!confirmed) return;

        var toDelete = _current;
        _current = null;
        OnDeleteNoteRequested?.Invoke(toDelete);
    }

    private void OnOpenYtClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        string url = btn.Tag?.ToString() switch
        {
            "1" => Yt1Box.Text.Trim(),
            "2" => Yt2Box.Text.Trim(),
            "3" => Yt3Box.Text.Trim(),
            _ => string.Empty
        };

        if (string.IsNullOrWhiteSpace(url))
        {
            ShowToast?.Invoke("Chưa nhập link YouTube ở ô này.", false);
            return;
        }

        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            url = "https://" + url;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast?.Invoke($"Không mở được link: {ex.Message}", false);
        }
    }

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        if (NoteRichBox.CanUndo) NoteRichBox.Undo();
        NoteRichBox.Focus();
    }

    private void OnRedoClick(object sender, RoutedEventArgs e)
    {
        if (NoteRichBox.CanRedo) NoteRichBox.Redo();
        NoteRichBox.Focus();
    }

    private void OnFontFamilyChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NoteRichBox == null || FontFamilyCombo.SelectedItem is not ComboBoxItem item) return;
        string? family = item.Content?.ToString();
        if (!string.IsNullOrWhiteSpace(family))
        {
            using (NoteRichBox.DeclareChangeBlock())
            {
                NoteRichBox.Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, new System.Windows.Media.FontFamily($"{family}, Yu Gothic UI, Meiryo"));
            }
            NoteRichBox.Focus();
        }
    }

    private void OnFontSizeComboChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NoteRichBox == null || FontSizeCombo.SelectedItem is not ComboBoxItem item) return;
        if (double.TryParse(item.Content?.ToString(), out double size))
        {
            using (NoteRichBox.DeclareChangeBlock())
            {
                NoteRichBox.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, size);
            }
            NoteRichBox.Focus();
        }
    }

    private void OnToggleStrikethroughClick(object sender, RoutedEventArgs e)
    {
        using (NoteRichBox.DeclareChangeBlock())
        {
            var current = NoteRichBox.Selection.GetPropertyValue(Inline.TextDecorationsProperty);
            bool hasStrike = current is TextDecorationCollection col && col.Contains(TextDecorations.Strikethrough[0]);
            NoteRichBox.Selection.ApplyPropertyValue(
                Inline.TextDecorationsProperty,
                hasStrike ? new TextDecorationCollection() : TextDecorations.Strikethrough);
        }
        NoteRichBox.Focus();
    }

    private void OnTextColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        string? tag = btn.Tag?.ToString();
        using (NoteRichBox.DeclareChangeBlock())
        {
            if (tag == "Default")
            {
                NoteRichBox.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, DependencyProperty.UnsetValue);
            }
            else if (!string.IsNullOrWhiteSpace(tag))
            {
                var color = (Color)ColorConverter.ConvertFromString(tag);
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                NoteRichBox.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, brush);
            }
        }
        NoteRichBox.Focus();
    }

    private void OnHighlightColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        string? tag = btn.Tag?.ToString();
        using (NoteRichBox.DeclareChangeBlock())
        {
            if (tag == "None")
            {
                NoteRichBox.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, DependencyProperty.UnsetValue);
                NoteRichBox.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, DependencyProperty.UnsetValue);
            }
            else if (!string.IsNullOrWhiteSpace(tag))
            {
                var bg = new SolidColorBrush((Color)ColorConverter.ConvertFromString(tag));
                bg.Freeze();
                var darkText = new SolidColorBrush(Color.FromRgb(15, 23, 42));
                darkText.Freeze();
                NoteRichBox.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, bg);
                NoteRichBox.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, darkText);
            }
        }
        NoteRichBox.Focus();
    }

    private void OnInsertTableClick(object sender, RoutedEventArgs e)
    {
        int rows = 3, cols = 3;
        if (sender is Button btn && btn.Tag?.ToString() == "4x4")
        {
            rows = 4;
            cols = 4;
        }

        using (NoteRichBox.DeclareChangeBlock())
        {
            var table = new Table
            {
                CellSpacing = 0,
                BorderBrush = (Brush)FindResource("BorderSubtle"),
                BorderThickness = new Thickness(0.75),
                Margin = new Thickness(0, 6, 0, 6)
            };

            for (int c = 0; c < cols; c++)
                table.Columns.Add(new TableColumn());

            var rowGroup = new TableRowGroup();
            for (int r = 0; r < rows; r++)
            {
                var row = new TableRow();
                for (int c = 0; c < cols; c++)
                {
                    var cell = new TableCell(new Paragraph(new Run(r == 0 ? $"Cột {c + 1}" : "")))
                    {
                        BorderBrush = (Brush)FindResource("BorderSubtle"),
                        BorderThickness = new Thickness(0.5),
                        Padding = new Thickness(8, 5, 8, 5)
                    };
                    if (r == 0)
                    {
                        cell.Background = (Brush)FindResource("AccentSoftBg");
                        cell.FontWeight = FontWeights.SemiBold;
                    }
                    row.Cells.Add(cell);
                }
                rowGroup.Rows.Add(row);
            }
            table.RowGroups.Add(rowGroup);

            var caretBlock = NoteRichBox.CaretPosition.Paragraph;
            if (caretBlock != null)
            {
                NoteRichBox.Document.Blocks.InsertAfter(caretBlock, table);
                NoteRichBox.Document.Blocks.InsertAfter(table, new Paragraph());
            }
            else
            {
                NoteRichBox.Document.Blocks.Add(table);
                NoteRichBox.Document.Blocks.Add(new Paragraph());
            }
        }
        NoteRichBox.Focus();
    }

    private void OnRichBoxTextChanged(object sender, TextChangedEventArgs e) => UpdateRichHintVisibility();

    private void UpdateRichHintVisibility()
    {
        if (RichHintText == null || NoteRichBox?.Document == null) return;
        RichHintText.Visibility = IsDocumentEmpty(NoteRichBox.Document) ? Visibility.Visible : Visibility.Collapsed;
    }

    private static bool IsDocumentEmpty(FlowDocument doc)
    {
        if (doc.Blocks.Count == 0) return true;
        if (doc.Blocks.Count > 1) return false;
        if (doc.Blocks.FirstBlock is not Paragraph p) return false;
        foreach (var inline in p.Inlines)
        {
            if (inline is Run r && !string.IsNullOrWhiteSpace(r.Text))
                return false;
            if (inline is not Run)
                return false;
        }
        return true;
    }

    private void OnRichBoxPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
                EditingCommands.DecreaseIndentation.Execute(null, NoteRichBox);
            else
                EditingCommands.IncreaseIndentation.Execute(null, NoteRichBox);
            e.Handled = true;
        }
        else if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (NoteRichBox.CanUndo) NoteRichBox.Undo();
            e.Handled = true;
        }
        else if (e.Key == Key.Y && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (NoteRichBox.CanRedo) NoteRichBox.Redo();
            e.Handled = true;
        }
        else if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            OnSaveNoteClick(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.V &&
                 (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == (ModifierKeys.Control | ModifierKeys.Shift) &&
                 System.Windows.Clipboard.ContainsImage())
        {
            ExtractImageFromClipboard();
            e.Handled = true;
        }
    }

    private void OnAiExtractImageClick(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Clipboard.ContainsImage())
        {
            AiExtractPopup.IsOpen = !AiExtractPopup.IsOpen;
            return;
        }

        PickAndExtractImageFile();
    }

    private void OnPopupPasteImageClick(object sender, RoutedEventArgs e)
    {
        AiExtractPopup.IsOpen = false;
        ExtractImageFromClipboard();
    }

    private void OnPopupPickImageClick(object sender, RoutedEventArgs e)
    {
        AiExtractPopup.IsOpen = false;
        PickAndExtractImageFile();
    }

    private void ExtractImageFromClipboard()
    {
        var img = System.Windows.Clipboard.GetImage();
        if (img == null)
        {
            ShowToast?.Invoke("Clipboard hiện không có ảnh.", false);
            return;
        }

        using var ms = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(img));
        encoder.Save(ms);
        _ = ExtractAndInsertImageAsync(ms.ToArray(), "image/png");
    }

    private void PickAndExtractImageFile()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Chọn ảnh bài học để AI trích xuất vào ghi chú",
            Filter = "Ảnh (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp"
        };
        if (dlg.ShowDialog() != true) return;

        string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
        string mime = ext switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
        _ = ExtractAndInsertImageAsync(File.ReadAllBytes(dlg.FileName), mime);
    }

    private async Task ExtractAndInsertImageAsync(byte[] bytes, string mime)
    {
        var settings = GetSettings?.Invoke() ?? new AppSettings();
        AiExtractImgBtn.IsEnabled = false;
        NotesProgressBar.Visibility = Visibility.Visible;
        ShowToast?.Invoke("⏳ AI đang đọc ảnh và giữ nguyên phân cấp gạch đầu dòng...", true);

        try
        {
            var (optBytes, optMime) = ImageOptimizer.OptimizeForAi(bytes, mime);
            var (ok, text, err, usage) = await _gemini.ExtractNoteFromImageAsync(
                settings.GeminiApiKey,
                settings.GeminiModel,
                optBytes,
                optMime);

            if (usage != null)
                OnAiUsageRecorded?.Invoke(usage);

            if (!ok)
            {
                ShowToast?.Invoke(err ?? "Không trích xuất được nội dung ảnh.", false);
                return;
            }

            InsertStructuredTextAtCaret(text);
            ShowToast?.Invoke("✅ Đã chèn nội dung từ ảnh vào vị trí con trỏ!", true);
        }
        finally
        {
            NotesProgressBar.Visibility = Visibility.Collapsed;
            AiExtractImgBtn.IsEnabled = true;
        }
    }

    private void InsertStructuredTextAtCaret(string rawText)
    {
        string normalized = rawText.Replace("\r\n", "\n").Replace('\r', '\n');
        // Strip accidental markdown code fences if any
        normalized = Regex.Replace(normalized, @"^```[a-zA-Z]*\n?", "");
        normalized = Regex.Replace(normalized, @"\n?```$", "");
        string[] lines = normalized.Split('\n');

        using (NoteRichBox.DeclareChangeBlock())
        {
            TextPointer caret = NoteRichBox.CaretPosition;
            Paragraph? currentPara = caret.Paragraph;
            bool replaceEmptyCurrentPara = currentPara != null &&
                string.IsNullOrWhiteSpace(new TextRange(currentPara.ContentStart, currentPara.ContentEnd).Text);

            Block? insertAfterBlock = currentPara;
            if (!replaceEmptyCurrentPara && currentPara != null)
            {
                TextPointer afterBreak = caret.InsertParagraphBreak();
                insertAfterBlock = caret.Paragraph;
                currentPara = afterBreak.Paragraph;
            }

            List? activeList = null;
            int activeListLevel = -1;
            bool activeListNumbered = false;
            Block? lastInserted = insertAfterBlock;

            void InsertBlockAtPos(Block block)
            {
                if (lastInserted != null && lastInserted.Parent is FlowDocument docParent)
                {
                    docParent.Blocks.InsertAfter(lastInserted, block);
                }
                else if (lastInserted != null && lastInserted.Parent is ListItem liParent && liParent.Parent is List parentList)
                {
                    // If caret was inside a ListItem, insert after the outer List
                    NoteRichBox.Document.Blocks.InsertAfter(parentList, block);
                }
                else
                {
                    NoteRichBox.Document.Blocks.Add(block);
                }
                lastInserted = block;
            }

            foreach (string rawLine in lines)
            {
                if (string.IsNullOrWhiteSpace(rawLine))
                {
                    activeList = null;
                    continue;
                }

                int spaceCount = 0;
                int idx = 0;
                while (idx < rawLine.Length && (rawLine[idx] == ' ' || rawLine[idx] == '\t'))
                {
                    spaceCount += rawLine[idx] == '\t' ? 2 : 1;
                    idx++;
                }
                int indentLevel = Math.Clamp(spaceCount / 2, 0, 5);
                string trimmed = rawLine[idx..].Trim();

                // Detect bullet or numbered prefix
                bool isBullet = false;
                bool isNumbered = false;
                string content = trimmed;

                var numMatch = Regex.Match(trimmed, @"^(\d+)[\.\)]\s+(.*)$");
                if (numMatch.Success)
                {
                    isNumbered = true;
                    content = numMatch.Groups[2].Value;
                }
                else if (trimmed.StartsWith("• ") || trimmed.StartsWith("- ") || trimmed.StartsWith("* ") ||
                         trimmed.StartsWith("・") || trimmed.StartsWith("◦ ") || trimmed.StartsWith("▪ "))
                {
                    isBullet = true;
                    content = trimmed[1..].TrimStart();
                }

                bool isHeading = false;
                if (!isBullet && !isNumbered && trimmed.StartsWith("#"))
                {
                    isHeading = true;
                    content = trimmed.TrimStart('#', ' ');
                }

                if (isBullet || isNumbered)
                {
                    if (activeList == null || activeListLevel != indentLevel || activeListNumbered != isNumbered)
                    {
                        activeList = new List
                        {
                            MarkerStyle = isNumbered
                                ? TextMarkerStyle.Decimal
                                : indentLevel switch
                                {
                                    0 => TextMarkerStyle.Disc,
                                    1 => TextMarkerStyle.Circle,
                                    _ => TextMarkerStyle.Square
                                },
                            Margin = new Thickness(indentLevel * 22, 2, 0, 2),
                            Padding = new Thickness(18, 0, 0, 0)
                        };
                        InsertBlockAtPos(activeList);
                        activeListLevel = indentLevel;
                        activeListNumbered = isNumbered;
                    }

                    var itemPara = new Paragraph(new Run(content)) { Margin = new Thickness(0, 1, 0, 1) };
                    activeList.ListItems.Add(new ListItem(itemPara));
                }
                else
                {
                    activeList = null;
                    var para = new Paragraph(new Run(content))
                    {
                        Margin = new Thickness(indentLevel * 22, isHeading ? 6 : 2, 0, 2)
                    };
                    if (isHeading)
                    {
                        para.FontWeight = FontWeights.Bold;
                        para.FontSize = 15;
                    }
                    InsertBlockAtPos(para);
                }
            }

            if (replaceEmptyCurrentPara && currentPara != null && lastInserted != currentPara)
            {
                NoteRichBox.Document.Blocks.Remove(currentPara);
            }

            if (lastInserted != null)
                NoteRichBox.CaretPosition = lastInserted.ContentEnd;
        }

        UpdateRichHintVisibility();
        NoteRichBox.Focus();
    }

    private void OnSendToAiClick(object sender, RoutedEventArgs e)
    {
        string plain = new TextRange(NoteRichBox.Document.ContentStart, NoteRichBox.Document.ContentEnd).Text.Trim();
        if (string.IsNullOrWhiteSpace(plain))
        {
            ShowToast?.Invoke("Ghi chép đang trống, chưa có nội dung để tách từ.", false);
            return;
        }
        OnSendTextToAiRequested?.Invoke(plain);
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => RenderList();
}
