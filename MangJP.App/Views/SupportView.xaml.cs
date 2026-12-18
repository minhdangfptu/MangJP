using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using MangJP.Core.Models;
using UserControl = System.Windows.Controls.UserControl;

namespace MangJP.App.Views;

public partial class SupportView : UserControl
{
    private string _appVersion = string.Empty;
    private AppSettings _settings = new();
    private MangJpDatabase _db = new();
    private bool _isCloudConnected;
    private string _syncMessage = string.Empty;

    public Func<string, string, string, string, Task<(bool Success, string Message)>>? OnSubmitTicketRequested { get; set; }
    public Func<Task<(bool Success, string Message)>>? OnTestMongoRequested { get; set; }
    public Action? OnReplayTourRequested { get; set; }
    public Action? OnOpenGuideRequested { get; set; }
    public Action<string, bool>? ShowToast { get; set; }

    public SupportView()
    {
        InitializeComponent();
        RenderFaq();
    }

    public void LoadData(string appVersion, MangJpDatabase db, AppSettings settings, bool isCloudConnected, string syncMessage)
    {
        _appVersion = appVersion;
        _db = db;
        _settings = settings;
        _isCloudConnected = isCloudConnected;
        _syncMessage = syncMessage;

        string userDisplay = string.IsNullOrWhiteSpace(_settings.CurrentUsername)
            ? "Khách (cục bộ)"
            : $"{_settings.CurrentUsername} ({_settings.CurrentEmail})";
        string cloudDisplay = string.IsNullOrWhiteSpace(_settings.CurrentUsername)
            ? "Chế độ Khách (không sync cloud)"
            : (_isCloudConnected ? $"Đã kết nối ({_syncMessage})" : $"Chưa đồng bộ ({_syncMessage})");

        DiagSummaryText.Text =
            $"• Phiên bản: {_appVersion}\n" +
            $"• Tài khoản: {userDisplay}\n" +
            $"• Cloud MongoDB: {cloudDisplay}\n" +
            $"• Model AI đang chọn: {_settings.GeminiModel}\n" +
            $"• Kho dữ liệu: {_db.Decks.Count} bộ thẻ · {_db.Items.Count} thẻ · {_db.LessonNotes.Count} ghi chép";
    }

    private string BuildDiagnosticsText()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"AppVersion: {_appVersion}");
        sb.AppendLine($"Account: {(string.IsNullOrWhiteSpace(_settings.CurrentUsername) ? "Guest" : _settings.CurrentUsername)}");
        sb.AppendLine($"CloudConnected: {_isCloudConnected} ({_syncMessage})");
        sb.AppendLine($"GeminiModel: {_settings.GeminiModel}");
        sb.AppendLine($"Counts: Decks={_db.Decks.Count}, Items={_db.Items.Count}, Notes={_db.LessonNotes.Count}");
        sb.AppendLine($"OS: {Environment.OSVersion}");
        return sb.ToString();
    }

    private async void OnSubmitTicketClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TicketTitleBox.Text) && string.IsNullOrWhiteSpace(TicketDescBox.Text))
        {
            ShowToast?.Invoke("Vui lòng nhập tiêu đề hoặc mô tả trước khi gửi.", false);
            return;
        }

        string category = (TicketCategoryCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Hỗ trợ";
        string title = TicketTitleBox.Text.Trim();
        string desc = TicketDescBox.Text.Trim();
        string diag = IncludeDiagCheck.IsChecked == true ? BuildDiagnosticsText() : string.Empty;

        SubmitTicketBtn.IsEnabled = false;
        SupportProgressBar.Visibility = Visibility.Visible;
        try
        {
            if (OnSubmitTicketRequested != null)
            {
                var (ok, msg) = await OnSubmitTicketRequested(category, title, desc, diag);
                ShowToast?.Invoke(msg, ok);
                if (ok)
                {
                    TicketTitleBox.Clear();
                    TicketDescBox.Clear();
                }
            }
        }
        finally
        {
            SupportProgressBar.Visibility = Visibility.Collapsed;
            SubmitTicketBtn.IsEnabled = true;
        }
    }

    private void OnCopyReportClick(object sender, RoutedEventArgs e)
    {
        string category = (TicketCategoryCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Hỗ trợ";
        var sb = new StringBuilder();
        sb.AppendLine($"[{category}] {TicketTitleBox.Text.Trim()}");
        sb.AppendLine(TicketDescBox.Text.Trim());
        if (IncludeDiagCheck.IsChecked == true)
        {
            sb.AppendLine();
            sb.AppendLine("--- Chẩn đoán ---");
            sb.Append(BuildDiagnosticsText());
        }
        System.Windows.Clipboard.SetText(sb.ToString());
        ShowToast?.Invoke("📋 Đã sao chép nội dung báo cáo!", true);
    }

    private async void OnTestCloudClick(object sender, RoutedEventArgs e)
    {
        if (OnTestMongoRequested == null) return;
        SupportProgressBar.Visibility = Visibility.Visible;
        try
        {
            var (ok, msg) = await OnTestMongoRequested();
            ShowToast?.Invoke(msg, ok);
        }
        finally
        {
            SupportProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private void OnOpenDataFolderClick(object sender, RoutedEventArgs e)
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MangJP");
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
    }

    private void OnViewStartupLogClick(object sender, RoutedEventArgs e)
    {
        string logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MangJP", "startup.log");
        if (!File.Exists(logPath))
        {
            ShowToast?.Invoke("Hiện chưa có file startup.log (không ghi nhận lỗi khởi động).", true);
            return;
        }
        Process.Start(new ProcessStartInfo("notepad.exe", logPath) { UseShellExecute = true });
    }

    private void OnCopyPhoneClick(object sender, RoutedEventArgs e)
    {
        System.Windows.Clipboard.SetText("0398826650");
        ShowToast?.Invoke("☕ Đã copy SĐT: 0398826650!", true);
    }

    private void OnCopyBankClick(object sender, RoutedEventArgs e)
    {
        System.Windows.Clipboard.SetText("00000106811");
        ShowToast?.Invoke("🏦 Đã copy STK TPBank: 00000106811 (DANGDINHMINH)!", true);
    }

    private void OnReplayTourClick(object sender, RoutedEventArgs e) => OnReplayTourRequested?.Invoke();

    private void OnOpenGuideClick(object sender, RoutedEventArgs e) => OnOpenGuideRequested?.Invoke();

    private void RenderFaq()
    {
        FaqListPanel.Children.Clear();
        (string Q, string A)[] faqs =
        [
            ("1. Gemini AI báo lỗi hoặc đợi lâu thì xử lý thế nào?",
             "Vào Cài đặt & Cloud → AI & Nhập liệu, chọn model 'gemini-3-flash-preview' hoặc 'gemini-flash-lite-latest' và giữ bật tùy chọn '⚡ Tiết kiệm token' ở màn Nhập AI."),
            ("2. Tại sao đăng nhập máy khác không thấy bộ thẻ vừa tạo?",
             "Kiểm tra badge trạng thái dưới logo: nếu đang ở 'Chế độ Khách', dữ liệu chỉ lưu trên máy hiện tại. Hãy đăng nhập tài khoản MăngJP và bấm '🔄 Đồng bộ ngay' khi có mạng."),
            ("3. Làm sao chuyển dữ liệu sang Excel hoặc Anki?",
             "Mở tab '📦 Nhập / Xuất dữ liệu', chọn bộ thẻ hoặc Tất cả, rồi chọn định dạng CSV (Excel UTF-8) hoặc TSV (Anki)."),
            ("4. Gửi OTP Quên mật khẩu cần cấu hình gì?",
             "Trong Cài đặt & Cloud → Hệ thống, nhập Gmail gửi OTP và App Password 16 ký tự (hoặc Resend API Key) rồi lưu cài đặt."),
            ("5. Bấm dấu X đóng cửa sổ có mất tiến trình hoặc tắt nhắc giờ học không?",
             "Không. MăngJP thu gọn xuống khay hệ thống (System Tray) để tiếp tục nhắc ôn tập và nhắc lịch học. Nhấp đúp biểu tượng ở khay để mở lại.")
        ];

        foreach (var (q, a) in faqs)
        {
            var box = new Border
            {
                BorderThickness = new Thickness(0.75),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };
            box.SetResourceReference(Border.BackgroundProperty, "BgSubCard");
            box.SetResourceReference(Border.BorderBrushProperty, "BorderDivider");

            var sp = new StackPanel();
            var qTb = new TextBlock
            {
                Text = q,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap
            };
            qTb.SetResourceReference(TextBlock.ForegroundProperty, "AccentSoftFg");
            sp.Children.Add(qTb);

            var aTb = new TextBlock
            {
                Text = a,
                FontSize = 12.2,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 19,
                Margin = new Thickness(0, 4, 0, 0)
            };
            aTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            sp.Children.Add(aTb);

            box.Child = sp;
            FaqListPanel.Children.Add(box);
        }
    }
}
