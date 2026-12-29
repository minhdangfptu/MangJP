using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Microsoft.Win32;
using Brush = System.Windows.Media.Brush;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using UserControl = System.Windows.Controls.UserControl;

namespace MangJP.App.Views;

public partial class ImportExportView : UserControl
{
    private MangJpDatabase _db = new();
    private List<ImportedCardRow> _pendingRows = [];
    private MangJpDatabase? _pendingJsonBackup;

    public Func<List<ImportedCardRow>, string?, string?, DeckCategory, Task>? OnImportRowsRequested { get; set; }
    public Func<MangJpDatabase, bool, Task>? OnImportBackupRequested { get; set; }
    public Action<string, bool>? ShowToast { get; set; }
    public Action<string, string>? ShowExportToast { get; set; }

    public ImportExportView()
    {
        InitializeComponent();
    }

    public void LoadData(MangJpDatabase db)
    {
        _db = db;
        RefreshCombos();
        UpdateExportPreview();
    }

    private void RefreshCombos()
    {
        ExportScopeCombo.Items.Clear();
        ExportScopeCombo.Items.Add(new ComboBoxItem { Content = $"Tất cả ({_db.Decks.Count} bộ thẻ)", Tag = "__ALL__" });
        foreach (var d in _db.Decks.OrderByDescending(x => x.CreatedAt))
        {
            int count = _db.Items.Count(i => i.DeckId == d.Id);
            ExportScopeCombo.Items.Add(new ComboBoxItem { Content = $"{d.Title} ({count} thẻ)", Tag = d.Id });
        }
        ExportScopeCombo.SelectedIndex = 0;

        ImportTargetDeckCombo.Items.Clear();
        ImportTargetDeckCombo.Items.Add(new ComboBoxItem { Content = "➕ Tạo bộ thẻ mới (hoặc theo tên trong file)", Tag = "__NEW__" });
        foreach (var d in _db.Decks.OrderByDescending(x => x.CreatedAt))
        {
            ImportTargetDeckCombo.Items.Add(new ComboBoxItem { Content = d.Title, Tag = d.Id });
        }
        ImportTargetDeckCombo.SelectedIndex = 0;
    }

    private void OnExportSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateExportPreview();

    private void UpdateExportPreview()
    {
        if (!IsLoaded || ExportScopeCombo.SelectedItem is not ComboBoxItem scopeItem) return;
        string tag = scopeItem.Tag?.ToString() ?? "__ALL__";
        string fmt = (ExportFormatCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "csv";

        if (tag == "__ALL__")
        {
            string extra = fmt == "json" ? $" · {_db.LessonNotes.Count} ghi chép" : string.Empty;
            ExportPreviewText.Text = $"{_db.Decks.Count} bộ thẻ · {_db.Items.Count} thẻ{extra}";
        }
        else
        {
            int count = _db.Items.Count(i => i.DeckId == tag);
            ExportPreviewText.Text = $"1 bộ thẻ · {count} thẻ";
        }
    }

    private void OnExportClick(object sender, RoutedEventArgs e)
    {
        if (_db.Decks.Count == 0 && _db.Items.Count == 0)
        {
            ShowToast?.Invoke("Kho dữ liệu đang trống, chưa có gì để xuất.", false);
            return;
        }

        string scopeTag = (ExportScopeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "__ALL__";
        string fmt = (ExportFormatCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "csv";

        var targetDecks = scopeTag == "__ALL__"
            ? _db.Decks
            : _db.Decks.Where(d => d.Id == scopeTag).ToList();
        var targetItems = scopeTag == "__ALL__"
            ? _db.Items
            : _db.Items.Where(i => i.DeckId == scopeTag).ToList();

        (string filter, string ext, string content) = fmt switch
        {
            "tsv" => ("Anki TSV (*.txt;*.tsv)|*.txt;*.tsv", ".txt", DeckPortabilityService.ExportAnkiTsv(targetDecks, targetItems)),
            "json" => ("MăngJP Backup JSON (*.json)|*.json", ".json",
                DeckPortabilityService.ExportBackupJson(_db, scopeTag == "__ALL__" ? null : [scopeTag])),
            _ => ("CSV Excel (*.csv)|*.csv", ".csv", DeckPortabilityService.ExportCsv(targetDecks, targetItems))
        };

        string defaultName = scopeTag == "__ALL__"
            ? $"MangJP_Backup_{DateTime.Now:yyyyMMdd}"
            : $"{SanitizeFileName(targetDecks.FirstOrDefault()?.Title ?? "MangJP_Deck")}_{DateTime.Now:yyyyMMdd}";

        var dlg = new SaveFileDialog
        {
            Title = "Lưu file dữ liệu MăngJP",
            Filter = filter,
            FileName = defaultName + ext
        };
        if (dlg.ShowDialog() != true) return;

        File.WriteAllText(dlg.FileName, content, new UTF8Encoding(fmt == "csv"));
        if (ShowExportToast != null)
            ShowExportToast.Invoke($"✅ Đã xuất {targetItems.Count} thẻ thành công!", dlg.FileName);
        else
            ShowToast?.Invoke($"✅ Đã xuất {targetItems.Count} thẻ ra file thành công!", true);
    }

    private void OnDownloadExcelTemplateClick(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Lưu tệp mẫu nhập Excel (.xlsx)",
            Filter = "Excel Workbook (*.xlsx)|*.xlsx",
            FileName = "MangJP_Template_NhapDuLieu.xlsx"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            File.WriteAllBytes(dlg.FileName, ExcelTemplateService.GenerateXlsxTemplate());
            if (ShowExportToast != null)
                ShowExportToast.Invoke("✅ Đã tải mẫu Excel (.xlsx) có dropdown & tab Hướng dẫn!", dlg.FileName);
            else
                ShowToast?.Invoke("✅ Đã lưu tệp mẫu Excel (.xlsx) thành công!", true);
        }
        catch (Exception ex)
        {
            ShowToast?.Invoke($"Lỗi lưu tệp mẫu: {ex.Message}", false);
        }
    }

    private void OnDownloadTsvTemplateClick(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Lưu tệp mẫu nhập Anki (.tsv)",
            Filter = "Anki TSV (*.tsv;*.txt)|*.tsv;*.txt",
            FileName = "MangJP_Template_Anki.tsv"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            File.WriteAllText(dlg.FileName, DeckPortabilityService.GenerateAnkiTsvTemplate(), new UTF8Encoding(false));
            if (ShowExportToast != null)
                ShowExportToast.Invoke("✅ Đã tải tệp mẫu Anki (.tsv)!", dlg.FileName);
            else
                ShowToast?.Invoke("✅ Đã lưu tệp mẫu Anki (.tsv) thành công!", true);
        }
        catch (Exception ex)
        {
            ShowToast?.Invoke($"Lỗi lưu tệp mẫu: {ex.Message}", false);
        }
    }

    private void OnPickImportFileClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Chọn file Excel, CSV, TSV hoặc JSON để nhập",
            Filter = "Tất cả định dạng hỗ trợ (*.xlsx;*.csv;*.tsv;*.txt;*.json)|*.xlsx;*.csv;*.tsv;*.txt;*.json|Excel (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv|Anki TSV (*.tsv;*.txt)|*.tsv;*.txt|JSON Backup (*.json)|*.json"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
            ImportPreviewListPanel.Children.Clear();
            _pendingRows.Clear();
            _pendingJsonBackup = null;

            if (ext == ".json")
            {
                string raw = File.ReadAllText(dlg.FileName, Encoding.UTF8);
                var backup = DeckPortabilityService.ImportBackupJson(raw);
                if (backup == null || (backup.Decks.Count == 0 && backup.Items.Count == 0 && backup.LessonNotes.Count == 0))
                {
                    ShowToast?.Invoke("File JSON không hợp lệ hoặc không chứa dữ liệu MăngJP.", false);
                    return;
                }
                _pendingJsonBackup = backup;
                ImportOptionsPanel.Visibility = Visibility.Visible;
                CsvTargetPanel.Visibility = Visibility.Collapsed;
                JsonModePanel.Visibility = Visibility.Visible;
                ConfirmImportBtn.Visibility = Visibility.Visible;
                ImportSummaryText.Text = $"📦 Đọc được bản sao lưu: {backup.Decks.Count} bộ thẻ · {backup.Items.Count} thẻ · {backup.LessonNotes.Count} ghi chép.";

                foreach (var d in backup.Decks.Take(20))
                {
                    int cnt = backup.Items.Count(i => i.DeckId == d.Id);
                    AddPreviewRow($"📚 {d.Title}", $"{d.Category.ToDisplayName()} · {cnt} thẻ");
                }
            }
            else
            {
                _pendingRows = ext == ".xlsx"
                    ? ExcelTemplateService.ImportXlsx(File.ReadAllBytes(dlg.FileName))
                    : DeckPortabilityService.ImportCsvOrTsv(File.ReadAllText(dlg.FileName, Encoding.UTF8));
                if (_pendingRows.Count == 0)
                {
                    ShowToast?.Invoke("Không đọc được thẻ nào từ file. Kiểm tra lại định dạng cột!", false);
                    return;
                }

                var (_, dups) = StudyItemDeduplicator.FilterDuplicates(_pendingRows.Select(r => r.Item), _db.Items);
                ImportOptionsPanel.Visibility = Visibility.Visible;
                CsvTargetPanel.Visibility = Visibility.Visible;
                JsonModePanel.Visibility = Visibility.Collapsed;
                ConfirmImportBtn.Visibility = Visibility.Visible;
                ImportNewDeckTitleBox.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
                ImportSummaryText.Text = dups.Count > 0
                    ? $"📄 Đọc được {_pendingRows.Count} thẻ (phát hiện {dups.Count} từ trùng đã có sẽ tự động bỏ qua)."
                    : $"📄 Đọc được {_pendingRows.Count} thẻ mới sẵn sàng nhập.";

                foreach (var row in _pendingRows.Take(35))
                {
                    string top = string.IsNullOrWhiteSpace(row.Item.Reading) ? row.Item.Term : $"{row.Item.Term} ({row.Item.Reading})";
                    AddPreviewRow(top, row.Item.Meaning);
                }
                if (_pendingRows.Count > 35)
                {
                    AddPreviewRow($"... và {_pendingRows.Count - 35} thẻ khác", string.Empty);
                }
            }
        }
        catch (Exception ex)
        {
            ShowToast?.Invoke($"Lỗi đọc file: {ex.Message}", false);
        }
    }

    private void OnImportTargetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || ImportTargetDeckCombo.SelectedItem is not ComboBoxItem item) return;
        NewDeckNameGrid.Visibility = item.Tag?.ToString() == "__NEW__" ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnConfirmImportClick(object sender, RoutedEventArgs e)
    {
        if (_pendingJsonBackup != null && OnImportBackupRequested != null)
        {
            bool replaceAll = JsonReplaceAllCheck.IsChecked == true;
            if (replaceAll && !ConfirmDialog.Show(Window.GetWindow(this),
                    "Xác nhận khôi phục toàn bộ",
                    "Thao tác này sẽ thay thế toàn bộ bộ thẻ & ghi chép hiện tại bằng file sao lưu. Tiếp tục?",
                    "Khôi phục"))
                return;

            await OnImportBackupRequested(_pendingJsonBackup, replaceAll);
            ResetImportPreview();
            return;
        }

        if (_pendingRows.Count > 0 && OnImportRowsRequested != null)
        {
            string? targetTag = (ImportTargetDeckCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            string? existingId = targetTag != null && targetTag != "__NEW__" ? targetTag : null;
            string? newTitle = string.IsNullOrWhiteSpace(ImportNewDeckTitleBox.Text) ? null : ImportNewDeckTitleBox.Text.Trim();
            var cat = ImportNewDeckCatCombo.SelectedIndex is >= 0 and <= 3
                ? (DeckCategory)ImportNewDeckCatCombo.SelectedIndex
                : DeckCategory.Vocabulary;

            await OnImportRowsRequested(_pendingRows, existingId, newTitle, cat);
            ResetImportPreview();
        }
    }

    private void ResetImportPreview()
    {
        _pendingRows.Clear();
        _pendingJsonBackup = null;
        ImportPreviewListPanel.Children.Clear();
        ImportOptionsPanel.Visibility = Visibility.Collapsed;
        ConfirmImportBtn.Visibility = Visibility.Collapsed;
    }

    private void AddPreviewRow(string title, string sub)
    {
        var row = new Border
        {
            Background = (Brush)FindResource("BgSubCard"),
            BorderBrush = (Brush)FindResource("BorderDivider"),
            BorderThickness = new Thickness(0.75),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 0, 6)
        };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("TextPrimary") });
        if (!string.IsNullOrWhiteSpace(sub))
            sp.Children.Add(new TextBlock { Text = sub, FontSize = 11.5, Foreground = (Brush)FindResource("TextSecondary"), TextTrimming = TextTrimming.CharacterEllipsis });
        row.Child = sp;
        ImportPreviewListPanel.Children.Add(row);
    }

    private static string SanitizeFileName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name.Trim();
    }
}
