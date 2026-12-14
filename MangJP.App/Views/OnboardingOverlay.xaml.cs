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
        bool ShowApiKeyInput = false);

    private static readonly OnboardingSlide[] Slides =
    [
        new(
            "🌸",
            "Chào mừng đến với MăngJP",
            "Ứng dụng học tiếng Nhật phong cách Quizlet Premium thuộc hệ sinh thái Măng Ecosystem — giúp bạn nạp từ mới mỗi ngày và ghi nhớ lâu dài.",
            [
                "• Quản lý bộ từ vựng, Kanji, mẫu ngữ pháp và ghi chú khoa học.",
                "• Tìm kiếm tiếng Việt không dấu cực nhanh trên toàn bộ kho từ.",
                "• Tự động đồng bộ đám mây MongoDB Atlas (khi cấu hình tài khoản)."
            ]),
        new(
            "✨",
            "Nhập bài học hàng ngày bằng AI hoặc Thủ công",
            "Vào tab '✨ Nhập AI (Ảnh / Chữ)' để đưa kiến thức mới vào mỗi ngày chỉ trong vài giây.",
            [
                "• Dán văn bản thô hoặc kéo thả / Ctrl+V ảnh chụp sách, màn hình.",
                "• Gemini Free API tự động tách thành Từ vựng, Kanji, Ngữ pháp, Ví dụ.",
                "• Nhập tay hỗ trợ chuyển nhanh Romaji ↔ Hiragana / Katakana / Kanji."
            ],
            ShowApiKeyInput: true),
        new(
            "🎯",
            "Đấu trường Học 5 chế độ chuẩn Quizlet Premium",
            "Mỗi bộ từ có thể học ngay với 5 chế độ tương tác đa dạng và phím tắt nhanh:",
            [
                "• 🃏 Flashcard: Bấm Space để lật thẻ, phím 1–4 để tự chấm mức độ nhớ.",
                "• 🔘 Trắc nghiệm & ✍ Điền từ: Luyện phản xạ nhận mặt chữ và gõ tiếng Nhật.",
                "• ⚡ Kết hợp (Learn Mode) & 🎮 Ghép thẻ tốc độ: Thi đấu bấm giờ, phá kỷ lục."
            ]),
        new(
            "🔔",
            "Spaced Repetition & Nhắc ôn ở System Tray",
            "Bạn sẽ không bao giờ quên từ cũ nhờ lịch ôn tập lặp lại ngắt quãng (SM-2) và thông báo Windows.",
            [
                "• Từ Chưa nhớ: Tự động đưa lên đầu hàng đợi và nhắc lại sau 10 phút.",
                "• Từ Đã nhớ: Giãn dần chu kỳ ôn (1 → 3 → 6 → 14+ ngày).",
                "• Bấm '⚡ Ôn tập thông minh' bất cứ lúc nào để giải quyết toàn bộ từ đến hạn."
            ])
    ];

    private int _stepIndex;

    public Action<string?>? OnCompleted { get; set; }

    public OnboardingOverlay()
    {
        InitializeComponent();
        RenderSlide();
    }

    public void StartTour(string? existingApiKey)
    {
        _stepIndex = 0;
        QuickApiKeyBox.Text = existingApiKey ?? string.Empty;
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

    private void FinishTour()
    {
        Visibility = Visibility.Collapsed;
        string? enteredKey = string.IsNullOrWhiteSpace(QuickApiKeyBox.Text) ? null : QuickApiKeyBox.Text.Trim();
        OnCompleted?.Invoke(enteredKey);
    }
}
