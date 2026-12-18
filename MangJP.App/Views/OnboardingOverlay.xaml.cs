using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MangJP.App.Services;
using Brush = System.Windows.Media.Brush;
using UserControl = System.Windows.Controls.UserControl;

namespace MangJP.App.Views;

public partial class OnboardingOverlay : UserControl
{
    private sealed record OnboardingSlide(
        string Icon,
        string Title,
        string Description,
        string[] Bullets,
        bool ShowMongoInput = false,
        bool ShowApiKeyInput = false);

    private static readonly OnboardingSlide[] Slides =
    [
        new(
            "🌸",
            "Chào mừng đến với MăngJP",
            "Ứng dụng học tiếng Nhật thông minh thuộc hệ sinh thái Măng Định Ecosystems — giúp bạn ghi chép, nạp từ mới bằng AI và ôn tập ghi nhớ lâu dài.",
            [
                "• Quản lý bộ từ vựng, Kanji, mẫu ngữ pháp và ghi chép bài học khoa học.",
                "• Tìm kiếm tiếng Việt không dấu cực nhanh trên toàn bộ kho từ.",
                "• Mặc định bảo mật không gắn sẵn key/CSDL chung — bạn có thể dùng offline ngay hoặc tự kết nối Cloud & AI ở 2 bước kế tiếp."
            ]),
        new(
            "☁",
            "Thiết lập Cơ sở dữ liệu (MongoDB Atlas — Tùy chọn)",
            "Nếu chỉ học trên 1 máy, bạn có thể bỏ qua bước này (dữ liệu tự lưu cục bộ). Để đồng bộ nhiều thiết bị và tài khoản đăng nhập:",
            [
                "• Bước 1: Tạo cụm miễn phí (M0 Sandbox) tại mongodb.com/atlas.",
                "• Bước 2: Vào Database Access tạo Username/Password, và Network Access mở IP (0.0.0.0/0).",
                "• Bước 3: Copy Connection String dạng mongodb+srv://... rồi thay <username> & <password> thật vào ô dưới (hoặc cài sau trong Cài đặt & Cloud)."
            ],
            ShowMongoInput: true),
        new(
            "✨",
            "Trợ lý AI Gemini tích hợp sẵn (Cấu hình bởi Admin)",
            "Dùng AI để đọc ảnh chụp giáo trình/vở viết và tách tự động thành Từ vựng, Kanji, Ngữ pháp chỉ trong vài giây.",
            [
                "• Gemini API Key được Quản trị viên (Admin) cấu hình tập trung trong CSDL và tự động đồng bộ cho mọi tài khoản.",
                "• Hỗ trợ dán nhiều ảnh cùng lúc (Ctrl+V), kiểm tra trùng từ sẵn có và chế độ tiết kiệm hạn mức.",
                "• Nếu chưa cần AI, bạn vẫn có thể dùng nút '⚡ Tách nhanh (Không cần AI)'."
            ],
            ShowApiKeyInput: false),
        new(
            "🎯",
            "6 chế độ học tập & Luyện viết Kana / Kanji",
            "Mỗi bộ thẻ hỗ trợ đầy đủ 6 chế độ luyện phản xạ cùng bảng vẽ tay ô lưới chữ thập kiểu Nhật:",
            [
                "• 🃏 Flashcard (Space lật, 1–4 chấm nhớ) · 🔘 Trắc nghiệm (tự chuyển câu) · 🎧 Nghe hiểu.",
                "• ✍ Điền từ · ⚡ Kết hợp (Trắc nghiệm → Điền từ) · 🎮 Ghép thẻ tốc độ bấm giờ.",
                "• ✍ Luyện viết Kana & Kanji: chấm % nét vẽ so với chữ mẫu và lưu điểm cao nhất."
            ]),
        new(
            "🔔",
            "Ôn tập thông minh, Lịch học & Khay hệ thống",
            "Theo dõi tiến độ trên Tổng quan học tập, lên lịch buổi học và nhận nhắc nhở tự động trên Windows.",
            [
                "• Thẻ Quên: ưu tiên đẩy lên đầu và nhắc lại sau 10 phút; Thẻ Nhớ: giãn chu kỳ 1 → 3 → 6 → 14+ ngày.",
                "• Đồng bộ lịch học với Google Calendar & cấu hình Gmail OTP Quên mật khẩu trong Cài đặt & Cloud.",
                "• Xem lại chi tiết mọi bước cấu hình bất kỳ lúc nào trong tab '📘 Hướng dẫn sử dụng'."
            ])
    ];

    private int _stepIndex;

    public Action<string?, string?, string?>? OnCompleted { get; set; }

    public OnboardingOverlay()
    {
        InitializeComponent();
        RenderSlide();
    }

    public void StartTour(string? existingApiKey, string? existingMongoUri = null, string? existingMongoDb = null)
    {
        _stepIndex = 0;
        QuickApiKeyBox.Text = existingApiKey ?? string.Empty;
        QuickMongoUriBox.Text = existingMongoUri ?? string.Empty;
        QuickMongoDbBox.Text = string.IsNullOrWhiteSpace(existingMongoDb) ? "HocNhatCungMangJP" : existingMongoDb;
        Visibility = Visibility.Visible;
        RenderSlide();
    }

    private void RenderSlide()
    {
        var slide = Slides[_stepIndex];
        StepBadgeText.Text = $"Bước {_stepIndex + 1} / {Slides.Length}";
        SlideIconText.Text = slide.Icon;
        SlideTitleText.Text = slide.Title;
        SlideDescText.Text = slide.Description;

        SlideBulletsPanel.Children.Clear();
        foreach (string bullet in slide.Bullets)
        {
            SlideBulletsPanel.Children.Add(new TextBlock
            {
                Text = bullet,
                FontSize = 12.5,
                Foreground = (Brush)FindResource("TextPrimary"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            });
        }

        QuickMongoPanel.Visibility = slide.ShowMongoInput ? Visibility.Visible : Visibility.Collapsed;
        QuickApiKeyPanel.Visibility = slide.ShowApiKeyInput ? Visibility.Visible : Visibility.Collapsed;
        PrevBtn.Visibility = _stepIndex > 0 ? Visibility.Visible : Visibility.Collapsed;
        NextBtn.Content = _stepIndex == Slides.Length - 1 ? "🚀 Bắt đầu học ngay!" : "Tiếp theo →";

        RenderDots();
        UiAnimations.AnimateViewEntrance(SlideContentPanel);
    }

    private void RenderDots()
    {
        DotsPanel.Children.Clear();
        for (int i = 0; i < Slides.Length; i++)
        {
            bool active = i == _stepIndex;
            DotsPanel.Children.Add(new Ellipse
            {
                Width = active ? 20 : 8,
                Height = 8,
                Fill = (Brush)FindResource(active ? "AccentPrimary" : "BorderSubtle"),
                Margin = new Thickness(0, 0, 6, 0)
            });
        }
    }

    private void OnPrevClick(object sender, RoutedEventArgs e)
    {
        if (_stepIndex > 0)
        {
            _stepIndex--;
            RenderSlide();
        }
    }

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_stepIndex < Slides.Length - 1)
        {
            _stepIndex++;
            RenderSlide();
        }
        else
        {
            FinishTour();
        }
    }

    private void OnSkipClick(object sender, RoutedEventArgs e) => FinishTour();

    private void OnOpenMongoAtlasClick(object sender, RoutedEventArgs e) => OpenExternalUrl("https://www.mongodb.com/atlas");

    private void OnOpenGeminiStudioClick(object sender, RoutedEventArgs e) => OpenExternalUrl("https://aistudio.google.com/apikey");

    private static void OpenExternalUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Ignore browser launch issues
        }
    }

    private void FinishTour()
    {
        Visibility = Visibility.Collapsed;
        string? enteredKey = string.IsNullOrWhiteSpace(QuickApiKeyBox.Text) ? null : QuickApiKeyBox.Text.Trim();
        string? enteredMongoUri = string.IsNullOrWhiteSpace(QuickMongoUriBox.Text) ? null : QuickMongoUriBox.Text.Trim();
        string? enteredMongoDb = string.IsNullOrWhiteSpace(QuickMongoDbBox.Text) ? null : QuickMongoDbBox.Text.Trim();
        OnCompleted?.Invoke(enteredKey, enteredMongoUri, enteredMongoDb);
    }
}
