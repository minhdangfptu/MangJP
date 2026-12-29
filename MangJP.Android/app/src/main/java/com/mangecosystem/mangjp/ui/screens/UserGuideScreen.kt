package com.mangecosystem.mangjp.ui.screens

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.mangecosystem.mangjp.core.AppSettings

private data class GuideItem(val title: String, val bullets: List<String>)

@Composable
fun UserGuideScreen() {
    var search by remember { mutableStateOf("") }
    val sections = remember {
        listOf(
            GuideItem("1. Bắt đầu nhanh & Đồng bộ tự động", listOf(
                "Ứng dụng tự động kết nối Server và sử dụng tính năng AI do Quản trị viên (Admin) cấu hình sẵn — bạn không cần nhập mã hay đường dẫn kỹ thuật nào.",
                "Đăng nhập chung tài khoản với bản máy tính để đồng bộ toàn bộ bộ thẻ, ghi chép, lịch học và tiến độ ôn tập.",
                "Quên mật khẩu? Liên hệ Admin: ${AppSettings.ADMIN_DISPLAY_NAME} · SĐT / Zalo: ${AppSettings.ADMIN_PHONE}."
            )),
            GuideItem("2. Điều hướng nhanh trên điện thoại", listOf(
                "5 tab chính ở thanh dưới cùng: Hôm nay · Thư viện · Ôn tập · Từ điển · Thêm.",
                "Trang Hôm nay có Trợ lý MăngJP AI tóm tắt số từ đến hạn, từ yếu, chuỗi ngày học và mục tiêu ngày.",
                "Mục Thêm tập hợp toàn bộ công cụ: Luyện viết, Giải bài AI, Nhập AI, Pomodoro, Ghi chép, Lịch học, Hướng dẫn và Cài đặt."
            )),
            GuideItem("3. Ôn tập thông minh (6 chế độ)", listOf(
                "Flashcard (chạm lật thẻ 3D mượt mà), Trắc nghiệm, Nghe hiểu, Điền từ, Kết hợp và Ghép thẻ.",
                "Trả lời đúng ở Trắc nghiệm / Nghe hiểu / Điền từ tự chuyển câu sau 1 giây.",
                "Thẻ mới, Đang học, Cần ôn và Đã thuộc (chu kỳ nhớ ≥ 7 ngày) được tính tự động chung cho mọi chế độ."
            )),
            GuideItem("4. Từ điển & Phân tích Kanji", listOf(
                "Tab Từ điển hỗ trợ tra nhanh tiếng Nhật, Romaji hoặc nghĩa Việt kèm gợi ý tra nhanh và lịch sử gần đây.",
                "Bấm biểu tượng 漢 trên thẻ ở Hôm nay, Từ điển hoặc Luyện viết để xem bộ thủ, âm On/Kun, mẹo nhớ và từ ghép (tự lưu lại để lần sau mở tức thì)."
            )),
            GuideItem("5. Nhập AI & Giải bài tập AI", listOf(
                "Nhập AI: hỗ trợ Chụp ảnh trực tiếp bằng camera hoặc chọn nhiều ảnh từ thư viện; từ có Kanji luôn ưu tiên cách đọc Hiragana/Katakana chuẩn.",
                "Khi quét bài học Kanji, AI tự lấy cả chữ Kanji đơn (kèm On/Kun và câu chuyện/mẹo nhớ từ slide) lẫn từ ghép.",
                "Giải bài AI: chụp/chọn ảnh đề bài hoặc dán câu hỏi để AI giải ngắn gọn và đánh dấu rõ đáp án."
            )),
            GuideItem("6. Luyện viết & Ghi chép (2 bước gọn gàng)", listOf(
                "Luyện viết: chọn Bảng chữ cái Hiragana, nhập chữ bất kỳ hoặc chọn bộ thẻ trước → sau đó vào bảng vẽ tập trung để luyện tô và chấm điểm chặt chẽ.",
                "Ghi chép bài học: chọn buổi học từ danh sách hoặc bấm + Bài mới → vào trình soạn thảo riêng để ghi nội dung, link bài giảng và BTVN.",
                "Mở Pomodoro từ góc trên bên phải hoặc mục Thêm để hẹn giờ 25p / 50p / Nghỉ 5p / 15p."
            ))
        )
    }

    val filtered = sections.filter {
        search.isBlank() || it.title.contains(search, ignoreCase = true) || it.bullets.any { b -> b.contains(search, ignoreCase = true) }
    }

    LazyColumn(
        modifier = Modifier.fillMaxSize(),
        contentPadding = PaddingValues(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        item {
            OutlinedTextField(
                value = search,
                onValueChange = { search = it },
                placeholder = { Text("Tìm kiếm hướng dẫn...") },
                singleLine = true,
                shape = RoundedCornerShape(16.dp),
                modifier = Modifier.fillMaxWidth()
            )
        }
        items(filtered) { sec ->
            Surface(
                shape = RoundedCornerShape(20.dp),
                color = MaterialTheme.colorScheme.surface,
                modifier = Modifier.fillMaxWidth()
            ) {
                Column(modifier = Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(7.dp)) {
                    Text(sec.title, fontSize = 15.sp, fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.primary)
                    sec.bullets.forEach { b ->
                        Text("•  $b", fontSize = 13.sp, lineHeight = 19.sp, color = MaterialTheme.colorScheme.onSurface)
                    }
                }
            }
        }
    }
}
