using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using UserControl = System.Windows.Controls.UserControl;

namespace MangJP.App.Views;

public partial class UserGuideView : UserControl
{
    private sealed record GuideSubBlock(string Heading, string[] Bullets, string? AccentNote = null);
    private sealed record GuideSection(
        string Id,
        string PillLabel,
        string Title,
        string Subtitle,
        string? TargetTab,
        string? TargetTabLabel,
        GuideSubBlock[] Blocks);

    private readonly List<GuideSection> _sections;
    private readonly Dictionary<string, Border> _sectionBorders = new();

    public Action<string>? OnNavigateToTab { get; set; }

    public UserGuideView()
    {
        InitializeComponent();
        _sections = BuildGuideSections();
        RenderGuide();
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => RenderGuide();

    private void RenderGuide()
    {
        GuideNavPillsPanel.Children.Clear();
        GuideSectionsPanel.Children.Clear();
        _sectionBorders.Clear();

        string query = GuideSearchBox?.Text ?? string.Empty;

        var filtered = _sections.Where(sec =>
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            var allText = new List<string> { sec.Title, sec.Subtitle, sec.PillLabel };
            foreach (var b in sec.Blocks)
            {
                allText.Add(b.Heading);
                allText.AddRange(b.Bullets);
                if (!string.IsNullOrWhiteSpace(b.AccentNote)) allText.Add(b.AccentNote);
            }
            return VietnameseSearchHelper.MatchesQuery(query, allText.ToArray());
        }).ToList();

        foreach (var sec in _sections)
        {
            bool visibleInFilter = filtered.Contains(sec);
            var pill = new Button
            {
                Content = sec.PillLabel,
                Style = (Style)FindResource("MiniActionButtonStyle"),
                Margin = new Thickness(0, 0, 6, 6),
                Opacity = visibleInFilter ? 1.0 : 0.45
            };
            pill.Click += (_, _) =>
            {
                if (GuideSearchBox != null && !string.IsNullOrWhiteSpace(GuideSearchBox.Text))
                    GuideSearchBox.Text = string.Empty;
                if (_sectionBorders.TryGetValue(sec.Id, out var target))
                    target.BringIntoView();
            };
            GuideNavPillsPanel.Children.Add(pill);
        }

        if (filtered.Count == 0)
        {
            var emptyTb = new TextBlock
            {
                Text = "Không tìm thấy mục hướng dẫn nào khớp với từ khóa của bạn.",
                FontSize = 13.5,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 40, 0, 0)
            };
            emptyTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            GuideSectionsPanel.Children.Add(emptyTb);
            return;
        }

        foreach (var sec in filtered)
        {
            var card = new Border
            {
                BorderThickness = new Thickness(0.75),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(20, 18, 20, 18),
                Margin = new Thickness(0, 0, 0, 14)
            };
            card.SetResourceReference(Border.BackgroundProperty, "BgCard");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderDivider");

            var stack = new StackPanel();

            var header = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleStack = new StackPanel();
            var secTitleTb = new TextBlock
            {
                Text = sec.Title,
                FontSize = 16.5,
                FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap
            };
            secTitleTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            titleStack.Children.Add(secTitleTb);

            var secSubTb = new TextBlock
            {
                Text = sec.Subtitle,
                FontSize = 12.5,
                Margin = new Thickness(0, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            secSubTb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            titleStack.Children.Add(secSubTb);

            Grid.SetColumn(titleStack, 0);
            header.Children.Add(titleStack);

            if (!string.IsNullOrWhiteSpace(sec.TargetTab) && !string.IsNullOrWhiteSpace(sec.TargetTabLabel))
            {
                var goBtn = new Button
                {
                    Content = sec.TargetTabLabel,
                    Style = (Style)FindResource("MiniActionButtonStyle"),
                    Padding = new Thickness(12, 6, 12, 6),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(12, 0, 0, 0)
                };
                string tab = sec.TargetTab;
                goBtn.Click += (_, _) => OnNavigateToTab?.Invoke(tab);
                Grid.SetColumn(goBtn, 1);
                header.Children.Add(goBtn);
            }

            stack.Children.Add(header);

            foreach (var blk in sec.Blocks)
            {
                var subBox = new Border
                {
                    BorderThickness = new Thickness(0.75),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(14, 11, 14, 11),
                    Margin = new Thickness(0, 0, 0, 10)
                };
                subBox.SetResourceReference(Border.BackgroundProperty, "BgSubCard");
                subBox.SetResourceReference(Border.BorderBrushProperty, "BorderDivider");

                var subStack = new StackPanel();
                var headingTb = new TextBlock
                {
                    Text = blk.Heading,
                    FontSize = 13.5,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 0, 0, 6)
                };
                headingTb.SetResourceReference(TextBlock.ForegroundProperty, "AccentSoftFg");
                subStack.Children.Add(headingTb);

                foreach (string bullet in blk.Bullets)
                {
                    var bulletTb = new TextBlock
                    {
                        Text = $"•  {bullet}",
                        FontSize = 12.5,
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = 20,
                        Margin = new Thickness(2, 0, 0, 4)
                    };
                    bulletTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
                    subStack.Children.Add(bulletTb);
                }

                if (!string.IsNullOrWhiteSpace(blk.AccentNote))
                {
                    var tipText = new TextBlock
                    {
                        Text = $"💡 Mẹo: {blk.AccentNote}",
                        FontSize = 12,
                        FontWeight = FontWeights.SemiBold,
                        TextWrapping = TextWrapping.Wrap
                    };
                    tipText.SetResourceReference(TextBlock.ForegroundProperty, "InfoFg");

                    var tipBox = new Border
                    {
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(10, 6, 10, 6),
                        Margin = new Thickness(0, 6, 0, 0),
                        Child = tipText
                    };
                    tipBox.SetResourceReference(Border.BackgroundProperty, "InfoBg");
                    subStack.Children.Add(tipBox);
                }

                subBox.Child = subStack;
                stack.Children.Add(subBox);
            }

            card.Child = stack;
            _sectionBorders[sec.Id] = card;
            GuideSectionsPanel.Children.Add(card);
        }
    }

    private static List<GuideSection> BuildGuideSections() =>
    [
        new(
            "overview",
            "1. Bắt đầu nhanh",
            "🚀 1. Bắt đầu nhanh & Giao diện chính",
            "Làm quen với giao diện, tài khoản Măng Ecosystem, chế độ Khách và thanh trạng thái bên trái.",
            "Settings",
            "Mở Cài đặt →",
            [
                new("Đăng nhập, Đăng ký & Chế độ Khách", [
                    "Ứng dụng tự động kết nối sẵn Server Cơ sở dữ liệu mặc định và đồng bộ cấu hình Gemini AI do Quản trị viên (Admin) thiết lập tập trung.",
                    "Đăng nhập hoặc Tạo tài khoản mới ngay lần đầu mở app (có nút con mắt ẩn/hiện mật khẩu). Nếu quên mật khẩu, bấm 'Quên mật khẩu?' để liên hệ Admin cấp lại.",
                    "Tài khoản đã đăng nhập tự động phân tách dữ liệu riêng theo từng người dùng và đồng bộ trực tuyến lên Server Cơ sở dữ liệu.",
                    "Nếu chọn 'Tiếp tục với tư cách khách': dữ liệu lưu cục bộ trên máy này, dùng ngay mà không cần tài khoản."
                ]),
                new("Thanh bên (Sidebar), Pomodoro & Thẻ theo dõi", [
                    "Bấm nút ☰ ở góc trên bên trái để thu gọn hoặc mở rộng thanh bên cho thoáng màn hình học.",
                    "Nhãn trạng thái dưới logo cho biết đang lưu trên máy hay Đã lưu trực tuyến (có thể bấm trực tiếp để đồng bộ ngay).",
                    "Thanh '⏱ Pomodoro & Mục tiêu ngày': bấm ▶ để bắt đầu ngay hoặc bấm vào đồng hồ để mở popup chọn 25p / 50p / Nghỉ 5p / Nghỉ 15p và đặt mục tiêu số phiên Pomodoro, số lượt ôn tập mỗi ngày.",
                    "Thẻ '🔥 Chuỗi học tập': đếm số ngày học liên tục và số lượt ôn hôm nay.",
                    "Thẻ '✨ Mức dùng AI': thống kê số lượt gọi AI và mức dùng thực tế trong ngày và tổng cộng.",
                    "Thanh tiêu đề phẳng phía trên (kiểu hiện đại, tự đổi màu Sáng/Tối) gồm 5 menu nhanh: 'MăngJP' (mở nhanh các màn hình học), 'Dữ liệu' (đồng bộ, nhập AI, giải bài AI, nhập/xuất), 'Hiển thị' (thu gọn sidebar, Sáng/Tối/Hệ thống), 'Cửa sổ' (thu nhỏ, phóng to, thoát), 'Trợ giúp' (hướng dẫn, cài đặt, phiên bản)."
                ], "Bấm nút đóng cửa sổ (X) sẽ lưu toàn bộ dữ liệu chờ và thoát hẳn ứng dụng (không còn chạy ngầm dưới khay hệ thống).")
            ]),

        new(
            "dashboard",
            "2. Tổng quan học tập",
            "📊 2. Tổng quan học tập",
            "Theo dõi tiến độ tổng thể, khối lượng thẻ sắp đến hạn và các từ hay quên nhất.",
            "Dashboard",
            "Mở Tổng quan →",
            [
                new("5 thẻ chỉ số tổng quan", [
                    "Chuỗi học tập: số ngày duy trì liên tiếp.",
                    "Lượt ôn hôm nay & độ chính xác trong ngày (% trả lời đúng).",
                    "Đã thuộc: tỷ lệ phần trăm số thẻ đã đạt chu kỳ nhớ >= 7 ngày trên toàn kho từ vựng.",
                    "Cần ôn / Quên: tổng số từ đang cần xử lý ngay (tách rõ số từ quên và số từ đến hạn ôn lại).",
                    "Mức dùng AI hôm nay: số lượt gọi AI và mức tiêu thụ trong ngày."
                ]),
                new("Biểu đồ & Ôn nhanh từ yếu", [
                    "Biểu đồ Lịch sử lượt ôn & thẻ mới: chuyển đổi nhanh giữa 7 ngày, 14 ngày và 30 ngày; rê chuột vào từng cột để xem chi tiết ngày đó.",
                    "Biểu đồ Dự báo thẻ đến hạn (7 ngày): biết trước ngày nào sắp có nhiều thẻ tới lịch ôn lại để chủ động phân bổ thời gian.",
                    "Top từ hay quên / cần ôn gấp: liệt kê các từ sai nhiều nhất; bấm loa 🔊 để nghe lại hoặc bấm '🎯 Ôn nhanh 15 từ yếu' để vào ôn ngay lập tức."
                ])
            ]),

        new(
            "notes",
            "3. Ghi chép",
            "📓 3. Ghi chép bài học & Trình soạn thảo",
            "Ghi chú nội dung buổi học, lưu link video và bóc chữ từ ảnh bài giảng bằng AI.",
            "Notes",
            "Mở Ghi chép →",
            [
                new("Quản lý buổi học & Link YouTube", [
                    "Bấm '+ Bài mới' để tạo ghi chép cho ngày học, đặt tiêu đề, chọn Ngày học & Giờ học.",
                    "Mục Link YouTube 1–3 cho phép lưu tối đa 3 video bài giảng và bấm nút ▶ để mở nhanh trên trình duyệt.",
                    "Bấm '💾 Lưu bài' (hoặc phím tắt Ctrl+S) để lưu, đồng bộ trực tuyến và đẩy lên Lịch Google nếu đã bật tự đồng bộ."
                ]),
                new("Trình soạn thảo định dạng & AI đọc ảnh bài giảng", [
                    "Hỗ trợ đổi Font chữ, Cỡ chữ, In đậm/Nghiêng/Gạch chân, Tô màu, Canh lề, Danh sách chấm/số, Chèn bảng.",
                    "Dùng phím Tab / Shift+Tab để thụt lề hoặc giảm thụt lề nhanh; Ctrl+Z / Ctrl+Y để hoàn tác/làm lại.",
                    "Bấm nút ảnh hoặc nhấn Ctrl+Shift+V khi đang copy ảnh chụp slide/vở viết: AI tự đọc và chèn thẳng nội dung vào vị trí con trỏ, giữ nguyên thụt dòng và gạch đầu dòng.",
                    "Bôi đen bất kỳ từ tiếng Nhật nào trong ghi chép rồi chuột phải chọn '📖 Tra từ đang chọn trong Từ điển' hoặc '✨ Gửi đoạn đang chọn sang Nhập AI'.",
                    "Chữ mặc định trong ghi chép tự động đổi màu theo chế độ Sáng ↔ Tối (không bị kẹt chữ trắng trên nền sáng hay chữ đen trên nền tối), vẫn giữ nguyên các màu nhấn (đỏ, cam, xanh dương, xanh lá) và nền highlight bạn chọn."
                ], "Khi lưu/xóa bài học, màn hình hiển thị thanh tiến trình đồng bộ để tránh bấm trùng thao tác; định dạng chữ (đậm, gạch chân, màu sắc, gạch đầu dòng) được giữ nguyên khi đồng bộ giữa Windows & Android.")
            ]),

        new(
            "library",
            "4. Thư viện",
            "📚 4. Thư viện & Quản lý Bộ thẻ",
            "Tìm kiếm, phân loại, tạo/sửa/gộp bộ thẻ và quản lý từng thẻ từ vựng.",
            "Library",
            "Mở Thư viện →",
            [
                new("4 thẻ trạng thái học & Bộ lọc bộ thẻ", [
                    "4 thẻ trạng thái rõ ràng ngay đầu trang: 🆕 Chưa học (thẻ mới), 📖 Đang học (đã đúng 1–2 lần, < 7 ngày), ⏰ Cần ôn lại (trả lời sai hoặc tới lịch ôn), 🏆 Đã thuộc (chu kỳ nhớ >= 7 ngày).",
                    "Mỗi bộ thẻ hiển thị ngày tạo, số thẻ, số thẻ đã thuộc và dòng '🕒 Lần ôn gần nhất' để biết bộ nào cần ưu tiên ôn.",
                    "Ô tìm từ vựng phía trên hỗ trợ tiếng Nhật, Kana và tiếng Việt không dấu (VD: gõ 'loi hua' sẽ ra 'lời hứa').",
                    "Bấm '+ Bộ mới' để tạo bộ thẻ mới kèm chọn loại bộ thẻ (Từ vựng / Ngữ pháp / Kanji / Khác); bấm '👁 Xem chi tiết' để mở danh sách toàn bộ thẻ trong bộ (kèm tìm kiếm không dấu, lọc trạng thái, xem ảnh thumbnail, nghe phát âm, gắn ảnh AI, sửa/xóa nhanh), hoặc bấm '✏ Sửa', '🗑 Xóa', '🔀 Gộp'."
                ]),
                new("Quản lý thẻ, Hình minh hoạ AI & Phân tích Kanji", [
                    "Bấm '+ Thêm thẻ' ở góc trên bảng chi tiết (hoặc trong màn '👁 Xem chi tiết') để thêm thủ công thẻ mới vào bộ đang chọn.",
                    "Mỗi thẻ hỗ trợ đính kèm hình minh hoạ: bấm '🖼 Ảnh' để tìm ảnh minh hoạ (ưu tiên Pixabay), bấm 'Tìm kiểu Soumatome' để tìm nhanh không cần AI, dán ảnh trực tiếp bằng Ctrl+V, chọn ảnh từ máy tính hoặc bấm '✨ AI gợi ý' khi cần.",
                    "Trên từng thẻ có các nút nhanh: 🔊 Phát âm, 漢 Phân tích Kanji (bộ thủ, âm On/Kun, Hán Việt, mẹo nhớ, từ ghép — tự lưu lại để lần sau mở tức thì), ✏ Sửa thẻ, ✕ Xóa thẻ (hoặc chuột phải vào dòng thẻ để tra từ điển / di chuyển / sao chép)."
                ])
            ]),

        new(
            "srs",
            "5. Ôn tập",
            "⚡ 5. Ôn tập thông minh & 6 chế độ học",
            "Hiểu lịch ôn tập lặp lại thông minh và sử dụng 6 chế độ luyện tập.",
            "SmartReview",
            "Mở Ôn tập →",
            [
                new("Lịch ôn thông minh & Chọn bộ ôn", [
                    "Màn Ôn tập thông minh cho phép tìm kiếm không dấu, lọc theo Loại bộ thẻ / Trạng thái / Tuần tạo, xem '🕒 Lần ôn gần nhất' trên từng bộ thẻ và sắp xếp theo nhiều tiêu chí.",
                    "Bấm '⚡ Ôn tất cả từ đến hạn', '🎯 Ôn từ yếu' (hiển thị đúng số lượng từ yếu thực tế) hoặc chọn 'Ôn đến hạn' / 'Ôn cả bộ' trên từng bộ thẻ.",
                    "Mức đánh giá SRS (tính chung cho cả Flashcard và Trắc nghiệm / Nghe hiểu / Điền từ): Quên/Sai (ôn lại sau 10 phút), Đúng lần 1–2 (Đang học: 1 → 3 ngày), Đúng >= 3 lần hoặc chu kỳ >= 7 ngày (Đã thuộc)."
                ]),
                new("6 chế độ học, Lưu phiên & Ý nghĩa màu ô vuông", [
                    "Hệ thống tự lưu phiên làm bài riêng cho từng chế độ: chuyển qua lại giữa Trắc nghiệm ↔ Nghe hiểu ↔ Điền từ ↔ Kết hợp ↔ Flashcard hoặc sang Tổng quan vẫn giữ nguyên kết quả và vị trí đang làm.",
                    "🃏 Flashcard: bấm thẻ hoặc Space để lật, phím R để ẩn/hiện cách đọc Kana, phím ← / → để chuyển thẻ không cần chấm, phím 1–4 để chấm điểm SRS, nút '🖼 Ảnh' ở góc trên phải để gắn/đổi hình minh hoạ (ảnh hiển thị ở mặt sau khi lật thẻ).",
                    "🔘 Trắc nghiệm: chọn 1 trong 4 nghĩa bằng chuột hoặc phím 1–4 (các ô đáp án gọn gàng không đánh số tiền tố), bấm 'あ Ẩn/Hiện đọc (R)' hoặc phím R để luyện nhận mặt Kanji; trả lời đúng tự chuyển câu sau 1 giây.",
                    "🎧 Nghe hiểu: tự động phát âm tiếng Nhật chuẩn qua bộ phát Windows mượt mà (ưu tiên Kana thật), bấm Space để nghe lại hoặc bấm '👁 Hiện chữ gợi ý'.",
                    "✍ Điền từ: gõ đáp án bằng Kanji hoặc Hiragana/Katakana, hỗ trợ nút Gợi ý chữ đầu.",
                    "⚡ Kết hợp: yêu cầu vượt qua Bước 1 (Trắc nghiệm) rồi tới Bước 2 (Điền từ) để ghi nhớ sâu.",
                    "🎮 Ghép thẻ: ghép nhanh 6 cặp Nhật – Việt tính giờ và lưu kỷ lục theo từng bộ (lưu nền không đơ máy).",
                    "Quy ước màu dãy ô số câu phía trên: ô Xanh = đúng/nhớ, ô Đỏ = sai/quên, ô có viền nổi bật = câu đang chọn hiện tại."
                ])
            ]),

        new(
            "writing",
            "6. Luyện viết",
            "✍ 6. Luyện viết Kana & Kanji",
            "Bảng vẽ tay ô lưới chữ thập kiểu Nhật giúp luyện nét Hiragana, Katakana và Kanji.",
            "Writing",
            "Mở Luyện viết →",
            [
                new("Chọn bộ ký tự & Bảng vẽ tay", [
                    "Chọn bộ thẻ ở danh sách bên trái (hệ thống ưu tiên xếp bộ Bảng chữ cái / Kanji lên đầu), hoặc nhập trực tiếp các chữ muốn tập vào ô nhập tay.",
                    "Tick 'Tách từ ghép thành từng ký tự đơn' để tự động tách các từ Kanji dài thành từng chữ đơn lẻ dễ luyện viết.",
                    "Bật/tắt '👁 Hiện chữ mờ' để tập tô theo nét chuẩn hoặc tự viết nhớ mặt chữ trên khung ô lưới chữ thập."
                ]),
                new("Chấm điểm chặt chẽ & Phân tích Kanji", [
                    "Chọn cỡ nét (Nhỏ / Vừa / Lớn), dùng '↩ Hoàn tác nét' nếu viết nhầm 1 nét hoặc '🧹 Xóa bảng' để viết lại.",
                    "Bấm '✓ Chấm điểm' để so khớp hình vẽ với chữ mẫu (có phạt điểm mạnh nếu tô kín ô hoặc vẽ quá ít nét).",
                    "Ô chữ đạt >= 70% chuyển sang màu Xanh; dưới 70% chuyển sang màu Đỏ; ô đang chọn luôn có viền dày nổi bật.",
                    "Với chữ Kanji, bấm nút '🔍 Phân tích' ngay cạnh nút phát âm để xem Hán Việt, âm On/Kun, bộ thủ, mẹo nhớ và từ ghép (tự lưu lại để lần sau mở tức thì)."
                ])
            ]),

        new(
            "importai",
            "7. Nhập AI",
            "✨ 7. Nhập AI (Ảnh / Chữ) & Tiết kiệm hạn mức",
            "Biến ảnh chụp sách giáo trình, ghi chú hoặc đoạn text thành bộ thẻ học hoàn chỉnh.",
            "Import",
            "Mở Nhập AI →",
            [
                new("Nhập đa nguồn (Nhiều ảnh + Chữ)", [
                    "Dán văn bản trực tiếp, kéo thả ảnh, bấm 'Dán ảnh' (Ctrl+V) hoặc 'Chọn ảnh' — hỗ trợ chọn nhiều ảnh cùng lúc để AI phân tích 1 lượt.",
                    "Ảnh kích thước lớn chụp từ điện thoại được tự động thu gọn thông minh trước khi gửi để tăng tốc độ và nhẹ dung lượng.",
                    "Check '⚡ Chế độ tiết kiệm' (khuyên dùng cho bản miễn phí): AI chỉ trích Từ + Cách đọc + Nghĩa gọn nhẹ, không tự tạo thêm ví dụ thừa; bỏ check nếu muốn AI tạo thêm câu ví dụ & ghi chú."
                ]),
                new("Kiểm tra trùng, Trích xuất Kanji đơn & Lưu bộ", [
                    "Khi quét bài học Kanji, AI tự động trích xuất cả chữ Kanji ĐỨNG MỘT MÌNH (kèm đầy đủ âm On/Kun, âm Hán Việt, đồng thời chép nguyên câu chuyện/mẹo nhớ 'MẸO:' và bộ thủ 'BỘ:' từ slide vào cột Ghi chú) cùng tất cả các từ ghép đi kèm.",
                    "Sau khi AI trả về kết quả, thanh trạng thái hiển thị số mục mới, mức điểm AI đã dùng và tự động tô vàng các từ đã tồn tại trong thư viện (ghi rõ tên bộ chứa từ trùng).",
                    "Hỗ trợ tách nhanh (Không cần AI) theo định dạng 'Từ - Cách đọc - Nghĩa', và bộ nút chuyển đổi nhanh sang Hiragana / Katakana / Kanji.",
                    "Chọn '➕ Tạo bộ từ mới' (kèm phân loại Từ vựng / Ngữ pháp / Kanji / Khác) hoặc chọn bộ thẻ có sẵn để thêm tiếp."
                ])
            ]),

        new(
            "solver",
            "8. Giải bài tập AI",
            "🧠 8. Giải bài tập tiếng Nhật bằng AI",
            "Dán ảnh chụp đề bài hoặc copy nội dung câu hỏi để AI giải đáp chi tiết từng câu.",
            "Solver",
            "Mở Giải bài tập →",
            [
                new("Cách nhập đề bài & Giải chi tiết", [
                    "Dán ảnh trực tiếp bằng Ctrl+V (hỗ trợ nhiều ảnh cùng lúc), bấm '🖼 Chọn ảnh' hoặc dán/gõ văn bản đề bài vào ô nhập.",
                    "Chọn trọng tâm dạng bài (Trắc nghiệm & Ngữ pháp, Kanji & Từ vựng, Đọc hiểu & Dịch câu, Sắp xếp câu / Điền trợ từ) để AI giải sát ý hơn.",
                    "Bấm '✨ Giải bài bằng AI': hệ thống trả về đáp án đúng, giải thích vì sao đúng/sai, dịch nghĩa câu hỏi và mục 'Từ vựng & Ngữ pháp cần nhớ' cuối bài.",
                    "Hỗ trợ nút '⏹ Hủy' khi đang chạy, '📋 Sao chép' toàn bộ lời giải hoặc bôi đen sao chép từng đoạn."
                ])
            ]),

        new(
            "dictionary",
            "9. Từ điển",
            "📖 9. Từ điển Nhật - Việt",
            "Tra nghĩa từ vựng trực tuyến (Nhật - Anh - Việt), phân tích Kanji và lưu thẳng vào bộ thẻ.",
            "Dictionary",
            "Mở Từ điển →",
            [
                new("Tra cứu nhanh, Phân tích Kanji & Lưu vào bộ thẻ", [
                    "Nhập từ tiếng Nhật, Kana hoặc Romaji rồi bấm Tra từ (lấy tối đa 4 kết quả chính xác nhất để phản hồi nhanh).",
                    "Với các từ chứa Kanji, bấm nút '🔍 Kanji' ngay trên dòng kết quả để xem bộ thủ, âm On/Kun, mẹo nhớ và từ ghép.",
                    "Hệ thống kiểm tra trùng sẵn với toàn bộ kho từ vựng trước khi lưu; bạn có thể chọn bộ thẻ đích bất kỳ hoặc tạo bộ mới ngay tại đây."
                ])
            ]),

        new(
            "calendar",
            "10. Lịch học",
            "📅 10. Lịch học, Google Calendar & Nhắc nhở",
            "Lên kế hoạch buổi học theo tháng, đồng bộ Google Calendar và nhận thông báo Windows.",
            "Calendar",
            "Mở Lịch học →",
            [
                new("Lập lịch buổi học & Đồng bộ Google Calendar", [
                    "Chọn ngày trên lịch tháng để xem các buổi học hoặc thêm nhanh buổi học mới (Tiêu đề, Giờ học, Tài liệu chuẩn bị).",
                    "Trong Cài đặt & Cloud → Cloud & Google Calendar: nhập Client ID/Secret và bấm Kết nối Google Calendar để mỗi lần lưu buổi học tự tạo/cập nhật sự kiện và nhắc trước (mặc định 120 phút).",
                    "Trong tab Thông báo & Giờ học: cấu hình nhắc ôn từ định kỳ (mặc định 180 phút / 3 tiếng, tự tắt trong giờ yên tĩnh 23:00–07:30) và nhắc trước giờ học trên Windows. Bấm 'Test thông báo ôn từ' để kiểm tra ngay bất cứ lúc nào."
                ])
            ]),

        new(
            "portability",
            "11. Nhập/Xuất & Phím tắt",
            "📦 11. Nhập/Xuất dữ liệu, Cloud & Phím tắt",
            "Sao lưu/chia sẻ dữ liệu sang Excel, Anki và tổng hợp phím tắt thao tác nhanh.",
            "Portability",
            "Mở Nhập / Xuất →",
            [
                new("Xuất & Nhập dữ liệu (Excel / Anki / Sao lưu)", [
                    "Bấm '📊 Tải mẫu Excel (.xlsx)' ngay trong màn Nhập dữ liệu để tải tệp mẫu chuẩn gồm 2 tab: 'Nhập dữ liệu' (có sẵn dropdown chọn Phân loại bộ & Loại thẻ) và 'Hướng dẫn' chi tiết từng cột.",
                    "Hỗ trợ nhập trực tiếp file Excel (.xlsx), file bảng tính (.csv), tệp Anki (.txt/.tsv) và tệp sao lưu MăngJP (.json).",
                    "Xuất bảng tính Excel (.csv): mở trực tiếp bằng Microsoft Excel không bị lỗi font chữ Nhật hay tiếng Việt.",
                    "Xuất tệp Anki (.txt): dùng để nhập trực tiếp sang Anki trên máy tính hoặc điện thoại.",
                    "Xuất / Nhập tệp sao lưu (.json): sao lưu toàn bộ bộ thẻ, thẻ từ và ghi chép bài học; khi nhập tệp sao lưu có thể chọn gộp thêm (tự bỏ qua trùng) hoặc khôi phục thay thế toàn bộ."
                ]),
                new("Cài đặt & Đồng bộ Server Cơ sở dữ liệu", [
                    "Trong Cài đặt & Cloud → Server Cơ sở dữ liệu: bấm '🔌 Kiểm tra kết nối' hoặc '🔄 Tải lại từ Server Cơ sở dữ liệu' để đồng bộ dữ liệu.",
                    "Nút '💾 Lưu toàn bộ cài đặt' chỉ hiện lên khi bạn thay đổi thông số trong Cài đặt.",
                    "Cấu hình Gemini API và thông số Server được Quản trị viên (Admin) quản lý tập trung; tài khoản người dùng tự động đồng bộ khi đăng nhập."
                ]),
                new("Tổng hợp phím tắt nhanh", [
                    "Ctrl + V (tại Nhập AI / Giải bài tập AI): Dán ảnh chụp màn hình vào danh sách phân tích.",
                    "Ctrl + Shift + V (tại Ghi chép bài học): Dùng AI trích xuất nội dung ảnh và chèn vào vị trí con trỏ.",
                    "Ctrl + S (tại Ghi chép bài học): Lưu ghi chép hiện tại.",
                    "Space (Flashcard / Nghe hiểu): Lật thẻ / Nghe lại phát âm.",
                    "R (Flashcard / Trắc nghiệm): Ẩn hoặc hiện cách đọc Kana.",
                    "Phím 1–4 (Flashcard / Trắc nghiệm / Nghe hiểu): Chấm mức độ nhớ hoặc chọn đáp án.",
                    "Phím ← / → (Ôn tập): Chuyển nhanh sang thẻ trước / thẻ tiếp theo."
                ])
            ]),

        new(
            "setup",
            "12. Server, AI & Tài khoản",
            "🔑 12. Kết nối Server, AI, Google Calendar & Hỗ trợ tài khoản",
            "Thông tin về kết nối Server Cơ sở dữ liệu tự động, Trợ lý AI tích hợp sẵn, Google Calendar và cấp lại mật khẩu.",
            "Settings",
            "Mở Cài đặt →",
            [
                new("1. Server Cơ sở dữ liệu (Tự động kết nối)", [
                    "Ứng dụng tự động kết nối Server Cơ sở dữ liệu ngay khi mở phần mềm (người dùng không cần nhập cấu hình ở màn hình đăng nhập).",
                    "Cấu hình kết nối Server được ẩn hoàn toàn khỏi người dùng thường; chỉ Admin mới có thể thay đổi trong mục Quản trị (Admin) → Hệ thống & Bảo trì.",
                    "Khi có kết nối internet, tài khoản và dữ liệu học tập của bạn tự động đồng bộ lên Server.",
                    "Nếu muốn kiểm tra lại hoặc kéo dữ liệu mới nhất, vào Cài đặt & Cloud → bấm '🔌 Kiểm tra kết nối' hoặc '🔄 Tải lại từ Server Cơ sở dữ liệu'."
                ], "Nếu mất mạng hoặc chưa kết nối được server, app vẫn cho phép học trên dữ liệu cục bộ và sẽ báo lỗi kết nối rõ ràng."),
                new("2. Trợ lý AI Gemini (Tích hợp sẵn · Admin cấu hình)", [
                    "Tính năng AI Gemini được Quản trị viên (Admin) cấu hình tập trung trên hệ thống.",
                    "Mọi tài khoản khi đăng nhập sẽ tự động sử dụng AI để dùng Nhập AI (Ảnh / Chữ), Giải bài tập AI, Phân tích Kanji, Từ điển AI và Trích xuất ảnh trong Ghi chép.",
                    "Ngoài ra, bạn vẫn có thể dùng nút '⚡ Tách nhanh (Không cần AI)' cho danh sách dạng 'Từ - Cách đọc - Nghĩa'."
                ]),
                new("3. Kết nối Google Calendar (Tuỳ chọn nâng cao)", [
                    "Mở Google Cloud Console (console.cloud.google.com) → tạo project → vào APIs & Services → Library và bật 'Google Calendar API'.",
                    "Vào Credentials → Create Credentials → OAuth client ID → chọn Application type là 'Desktop app'.",
                    "Copy Client ID (và Client Secret nếu có) dán vào Cài đặt & Cloud → Kết nối Google Calendar.",
                    "Bấm nút kết nối trên ứng dụng, đăng nhập tài khoản Google trên trình duyệt để cấp quyền; từ đó mỗi lần lưu buổi học sẽ tự đẩy sang Lịch Google."
                ]),
                new("4. Quên mật khẩu & Cấp lại bởi Quản trị viên", [
                    "Khi quên mật khẩu, bấm 'Quên mật khẩu?' ở màn hình đăng nhập để xem thông tin liên hệ Admin (Minh Đặng VNR · SĐT / Zalo: 0398826650).",
                    "Nhắn tên đăng nhập hoặc email cho Admin để được đặt lại mật khẩu mới trực tiếp qua trang Quản trị của Admin."
                ])
            ])
    ];
}
