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
            "1. Tổng quan",
            "🚀 1. Tổng quan & Bắt đầu nhanh",
            "Làm quen với giao diện, tài khoản Măng Ecosystem, chế độ Khách và thanh trạng thái bên trái.",
            "Settings",
            "Mở Cài đặt →",
            [
                new("Đăng nhập, Đăng ký & Chế độ Khách", [
                    "Mặc định khi mới cài đặt, phần mềm để trống API Key và chuỗi kết nối CSDL để đảm bảo bảo mật riêng tư. Bạn có thể cấu hình nhanh ở cửa sổ Onboarding ban đầu hoặc xem mục 11 bên dưới.",
                    "Đăng nhập hoặc Tạo tài khoản mới ngay lần đầu mở app (có nút con mắt ẩn/hiện mật khẩu và chức năng Quên mật khẩu nhận OTP qua email).",
                    "Tài khoản đã đăng nhập tự động phân tách dữ liệu riêng theo từng người dùng và đồng bộ trực tuyến (sau khi đã điền MongoDB Connection String).",
                    "Nếu chọn 'Tiếp tục với tư cách khách': dữ liệu lưu hoàn toàn trên máy này, dùng ngay mà không cần kết nối MongoDB."
                ]),
                new("Thanh bên (Sidebar) & Hai thẻ theo dõi", [
                    "Bấm nút ☰ ở góc trên bên trái để thu gọn hoặc mở rộng thanh bên cho thoáng màn hình học.",
                    "Nhãn trạng thái dưới logo cho biết đang lưu trên máy, Đã lưu trực tuyến hay Chưa đồng bộ trực tuyến (có thể bấm trực tiếp để đồng bộ ngay).",
                    "Thẻ '🔥 Chuỗi học tập': đếm số ngày học liên tục và số lượt ôn hôm nay.",
                    "Thẻ '✨ Mức dùng AI': thống kê số lượt gọi AI và mức dùng thực tế trong ngày và tổng cộng."
                ], "App chạy ngầm dưới khay hệ thống khi bấm đóng cửa sổ (X); nhấp đúp biểu tượng MăngJP ở khay để mở lại hoặc chuột phải chọn 'Thoát hẳn'.")
            ]),

        new(
            "dashboard",
            "2. Tổng quan",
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
                    "Bôi đen bất kỳ từ tiếng Nhật nào trong ghi chép rồi chuột phải chọn '📖 Tra từ đang chọn trong Từ điển' hoặc '✨ Gửi đoạn đang chọn sang Nhập AI'."
                ], "Khi lưu/xóa bài học, màn hình hiển thị thanh tiến trình đồng bộ để tránh bấm trùng thao tác.")
            ]),

        new(
            "library",
            "4. Thư viện",
            "📚 4. Thư viện & Quản lý Bộ thẻ",
            "Tìm kiếm, phân loại, tạo/sửa/gộp bộ thẻ và quản lý từng thẻ từ vựng.",
            "Library",
            "Mở Thư viện →",
            [
                new("Lọc, Tìm kiếm & Phân loại bộ thẻ", [
                    "Ô tìm từ vựng phía trên hỗ trợ tiếng Nhật, Kana và tiếng Việt không dấu (VD: gõ 'loi hua' sẽ ra 'lời hứa').",
                    "Kết hợp chip trạng thái (Tất cả, Chưa nhớ, Đến hạn, Mới, Đã thuộc) cùng bộ lọc bộ thẻ theo Tên, Loại (Từ vựng / Ngữ pháp / Kanji / Khác) và Tuần tạo.",
                    "Bấm '+ Bộ mới' để tạo bộ thẻ mới kèm chọn loại bộ thẻ; bấm '✏ Sửa', '🗑 Xóa' hoặc '🔀 Gộp' ngay trên từng bộ thẻ."
                ]),
                new("Quản lý thẻ chi tiết trong bộ", [
                    "Bấm '+ Thêm thẻ' ở góc trên bảng chi tiết bên phải để thêm thủ công từng thẻ mới vào bộ đang chọn.",
                    "Trên từng thẻ có các nút nhanh: 🔊 Phát âm, 📖 Tra từ điển Nhật - Việt, 📦 Di chuyển/Sao chép sang bộ khác, ✏ Sửa thẻ, ✕ Xóa thẻ (hoặc chuột phải vào dòng thẻ để mở menu nhanh).",
                    "Các thao tác tạo mới/chỉnh sửa trong modal đều có thanh progress bar chạy ngay trong modal tới khi lưu & đồng bộ xong."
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
                    "Màn Ôn tập thông minh cho phép tìm kiếm không dấu, lọc theo Loại bộ thẻ / Trạng thái (Cần ôn, Có từ chưa nhớ, Đã xong) / Tuần tạo và sắp xếp theo nhiều tiêu chí.",
                    "Bấm '⚡ Ôn tất cả từ đến hạn' để học gộp toàn bộ thẻ quên/đến hạn, hoặc chọn 'Ôn đến hạn' / 'Ôn cả bộ' trên từng bộ thẻ, hoặc '🎯 Ôn 15 từ yếu'.",
                    "Mức đánh giá ở Flashcard: 1 · Quên (ôn lại sau 10 phút), 2 · Khó (giãn ngắn), 3 · Nhớ (1 → 3 → ... ngày), 4 · Rất dễ (chu kỳ dài hơn, >= 7 ngày chuyển thành Đã thuộc)."
                ]),
                new("6 chế độ học & Ý nghĩa màu ô vuông", [
                    "🃏 Flashcard: bấm thẻ hoặc Space để lật, phím R để ẩn/hiện cách đọc Kana, phím ← / → để chuyển thẻ không cần chấm, phím 1–4 để chấm điểm SRS.",
                    "🔘 Trắc nghiệm: chọn 1 trong 4 nghĩa bằng chuột hoặc phím 1–4; trả lời đúng tự chuyển câu sau 2 giây.",
                    "🎧 Nghe hiểu: tự phát âm tiếng Nhật và ẩn chữ, bấm Space để nghe lại hoặc bấm '👁 Hiện chữ gợi ý' nếu cần hỗ trợ.",
                    "✍ Điền từ: gõ đáp án bằng Kanji hoặc Hiragana/Katakana, hỗ trợ nút Gợi ý chữ đầu.",
                    "⚡ Kết hợp: yêu cầu vượt qua Bước 1 (Trắc nghiệm) rồi tới Bước 2 (Điền từ) để ghi nhớ sâu.",
                    "🎮 Ghép thẻ: ghép nhanh 6 cặp Nhật – Việt tính giờ và lưu kỷ lục theo từng bộ.",
                    "Quy ước màu dãy ô số câu phía trên: ô Xanh = đã trả lời đúng/nhớ, ô Đỏ = trả lời sai/quên, ô có viền nổi bật = câu đang chọn hiện tại."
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
                new("Chấm điểm & Quy ước màu ô chữ", [
                    "Chọn cỡ nét (Nhỏ / Vừa / Lớn), dùng '↩ Hoàn tác nét' nếu viết nhầm 1 nét hoặc '🧹 Xóa bảng' để viết lại.",
                    "Bấm '✓ Chấm điểm' để hệ thống so khớp hình vẽ với chữ mẫu và chấm điểm %.",
                    "Ô chữ đạt >= 70% chuyển sang màu Xanh; dưới 70% chuyển sang màu Đỏ; ô đang chọn luôn có viền dày nổi bật để dễ phân biệt."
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
                new("Kiểm tra trùng, Chuyển đổi Kana/Kanji & Lưu bộ", [
                    "Sau khi AI trả về kết quả, thanh trạng thái hiển thị số mục mới, mức điểm AI đã dùng và tự động tô vàng các từ đã tồn tại trong thư viện (ghi rõ tên bộ chứa từ trùng).",
                    "Hỗ trợ tách nhanh (Không cần AI) theo định dạng 'Từ - Cách đọc - Nghĩa', và bộ nút chuyển đổi nhanh sang Hiragana / Katakana / Kanji.",
                    "Chọn '➕ Tạo bộ từ mới' (kèm phân loại Từ vựng / Ngữ pháp / Kanji / Khác) hoặc chọn bộ thẻ có sẵn để thêm tiếp."
                ])
            ]),

        new(
            "dictionary",
            "8. Từ điển",
            "📖 8. Từ điển Nhật - Việt",
            "Tra nghĩa từ vựng trực tuyến (Nhật - Anh - Việt) và lưu thẳng vào bộ thẻ.",
            "Dictionary",
            "Mở Từ điển →",
            [
                new("Tra cứu nhanh & Lưu vào bộ thẻ", [
                    "Nhập từ tiếng Nhật, Kana hoặc Romaji rồi bấm Tra từ (lấy tối đa 4 kết quả chính xác nhất để phản hồi nhanh).",
                    "Có thể gọi tra trực tiếp bằng nút 📖 trên thẻ ở Thư viện hoặc chuột phải từ màn Ghi chép bài học.",
                    "Hệ thống kiểm tra trùng sẵn với toàn bộ kho từ vựng trước khi lưu; bạn có thể chọn bộ thẻ đích bất kỳ hoặc tạo bộ mới ngay tại đây."
                ])
            ]),

        new(
            "calendar",
            "9. Lịch học",
            "📅 9. Lịch học, Google Calendar & Nhắc nhở",
            "Lên kế hoạch buổi học theo tháng, đồng bộ Google Calendar và nhận thông báo Windows.",
            "Calendar",
            "Mở Lịch học →",
            [
                new("Lập lịch buổi học & Đồng bộ Google Calendar", [
                    "Chọn ngày trên lịch tháng để xem các buổi học hoặc thêm nhanh buổi học mới (Tiêu đề, Giờ học, Tài liệu chuẩn bị).",
                    "Trong Cài đặt & Cloud → Cloud & Google Calendar: nhập Client ID/Secret và bấm Kết nối Google Calendar để mỗi lần lưu buổi học tự tạo/cập nhật sự kiện và nhắc trước (mặc định 120 phút).",
                    "Trong tab Thông báo & Giờ học: cấu hình nhắc ôn từ định kỳ và nhắc trước giờ học trên Windows theo mẫu thông báo tùy chỉnh."
                ])
            ]),

        new(
            "portability",
            "10. Nhập/Xuất & Cài đặt",
            "📦 10. Nhập/Xuất dữ liệu, Cloud & Phím tắt",
            "Sao lưu/chia sẻ dữ liệu sang Excel, Anki và tổng hợp phím tắt thao tác nhanh.",
            "Portability",
            "Mở Nhập / Xuất →",
            [
                new("Xuất & Nhập dữ liệu (Excel / Anki / Sao lưu)", [
                    "Xuất bảng tính Excel (.csv): mở trực tiếp bằng Microsoft Excel không bị lỗi font chữ Nhật hay tiếng Việt.",
                    "Xuất tệp Anki (.txt): dùng để nhập trực tiếp sang Anki trên máy tính hoặc điện thoại.",
                    "Xuất / Nhập tệp sao lưu (.json): sao lưu toàn bộ bộ thẻ, thẻ từ và ghi chép bài học; khi nhập tệp sao lưu có thể chọn gộp thêm (tự bỏ qua trùng) hoặc khôi phục thay thế toàn bộ."
                ]),
                new("Cài đặt AI, Cloud & Gửi OTP Quên mật khẩu", [
                    "Cài đặt & Cloud → AI & Nhập liệu: cấu hình Gemini API Key và chọn model (khuyên dùng gemini-3-flash-preview hoặc gemini-flash-lite-latest cho tốc độ cao; hệ thống tự fallback nếu model chính bị chậm >28s).",
                    "Nút '💾 Lưu toàn bộ cài đặt' chỉ hiện lên khi bạn thay đổi thông số trong Cài đặt.",
                    "Gửi OTP Quên mật khẩu: hỗ trợ Gmail App Password (16 ký tự, không cần tên miền riêng) hoặc Resend API Key."
                ]),
                new("Tổng hợp phím tắt nhanh", [
                    "Ctrl + V (tại Nhập AI): Dán ảnh chụp màn hình vào danh sách phân tích.",
                    "Ctrl + Shift + V (tại Ghi chép bài học): Dùng AI trích xuất nội dung ảnh và chèn vào vị trí con trỏ.",
                    "Ctrl + S (tại Ghi chép bài học): Lưu ghi chép hiện tại.",
                    "Space (Flashcard / Nghe hiểu): Lật thẻ / Nghe lại phát âm.",
                    "R (Flashcard): Ẩn hoặc hiện cách đọc Kana.",
                    "Phím 1–4 (Flashcard / Trắc nghiệm / Nghe hiểu): Chấm mức độ nhớ hoặc chọn đáp án.",
                    "Phím ← / → (Ôn tập): Chuyển nhanh sang thẻ trước / thẻ tiếp theo."
                ])
            ]),

        new(
            "setup",
            "11. Cấu hình DB & AI",
            "🔑 11. Hướng dẫn Cấu hình ban đầu (Database, Gemini AI, Google & OTP)",
            "Thiết lập đầy đủ từng bước cho lần đầu sử dụng: kết nối MongoDB Atlas, lấy Gemini API Key miễn phí, Google Calendar và Email OTP.",
            "Settings",
            "Mở Cài đặt →",
            [
                new("1. Cấu hình Cơ sở dữ liệu MongoDB Atlas (Miễn phí · Đồng bộ đám mây)", [
                    "Truy cập mongodb.com/atlas, đăng ký tài khoản miễn phí và tạo Cluster gói Free (M0 Sandbox).",
                    "Trong menu Database Access: tạo Database User (tên đăng nhập & mật khẩu, nên đặt quyền Read and write to any database).",
                    "Trong menu Network Access: bấm Add IP Address → Allow Access from Anywhere (0.0.0.0/0) để máy tính & điện thoại kết nối được.",
                    "Bấm Connect → Drivers → copy Connection String (dạng mongodb+srv://<username>:<password>@<cluster>.mongodb.net/).",
                    "Thay thế đúng <username> và <password> vừa tạo (xóa bỏ dấu ngoặc nhọn < >), dán vào Cài đặt & Cloud → Cloud & Google Calendar → Connection String.",
                    "Giữ nguyên Tên Database mặc định là HocNhatCungMangJP (hoặc đặt tên riêng của bạn), bấm '🔌 Kiểm tra kết nối' → khi báo thành công thì bấm '💾 Lưu toàn bộ cài đặt'."
                ], "Nếu chưa muốn cấu hình MongoDB ngay, bạn có thể để trống: ứng dụng vẫn lưu toàn bộ từ vựng, ghi chép và lịch học bằng tệp cục bộ trên máy."),
                new("2. Lấy & gắn Gemini API Key miễn phí (Google AI Studio)", [
                    "Truy cập aistudio.google.com/apikey và đăng nhập tài khoản Google.",
                    "Bấm 'Create API Key' → chọn dự án bất kỳ (hoặc tạo dự án mới) → copy chuỗi API Key (thường bắt đầu bằng AIza...).",
                    "Dán vào Cài đặt & Cloud → AI & Nhập liệu → Gemini API Key (hoặc dán ngay ở Bước 3 của hướng dẫn Onboarding ban đầu).",
                    "Chọn Model AI: khuyên dùng gemini-3-flash-preview hoặc gemini-flash-lite-latest (tốc độ nhanh, có cơ chế tự chuyển model dự phòng nếu phản hồi chậm >28 giây)."
                ], "Nếu chưa gắn Gemini API Key, bạn vẫn dùng được nút '⚡ Tách nhanh (Không cần AI)' cho danh sách dạng 'Từ - Cách đọc - Nghĩa' và đầy đủ 6 chế độ học."),
                new("3. Kết nối Google Calendar (OAuth 2.0 Desktop App)", [
                    "Mở Google Cloud Console (console.cloud.google.com) → tạo project → vào APIs & Services → Library và bật 'Google Calendar API'.",
                    "Vào Credentials → Create Credentials → OAuth client ID → chọn Application type là 'Desktop app'.",
                    "Copy Client ID (và Client Secret nếu có) dán vào Cài đặt & Cloud → Kết nối Google Calendar.",
                    "Bấm nút kết nối trên ứng dụng, đăng nhập tài khoản Google trên trình duyệt để cấp quyền; từ đó mỗi lần lưu buổi học sẽ tự đẩy sang Lịch Google."
                ]),
                new("4. Quên mật khẩu & Cấp lại bởi Quản trị viên", [
                    "Khi quên mật khẩu, bấm 'Quên mật khẩu?' ở màn hình đăng nhập để xem thông tin liên hệ Admin (Minh Đặng VNR · SĐT / Zalo: 0398826650).",
                    "Nhắn tên đăng nhập hoặc email cho Admin để được đặt lại mật khẩu mới trực tiếp qua module Quản trị."
                ])
            ])
    ];
}
