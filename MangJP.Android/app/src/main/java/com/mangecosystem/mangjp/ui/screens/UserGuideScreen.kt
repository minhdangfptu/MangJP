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
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.mangecosystem.mangjp.core.AppSettings

private data class GuideItem(val title: String, val bullets: List<String>)

@Composable
fun UserGuideScreen() {
    var search by remember { mutableStateOf("") }
    val sections = remember {
        listOf(
            GuideItem("1. Bắt đầu nhanh & Đồng bộ tự động", listOf(
                "Ứng dụng tự động kết nối Server Cơ sở dữ liệu mặc định và đồng bộ Gemini AI từ Quản trị viên (Admin).",
                "Đăng nhập chung tài khoản với bản Windows để dùng toàn bộ bộ từ, ghi chép và tiến độ SRS trên cả 2 thiết bị.",
                "Quên mật khẩu? Liên hệ Admin: ${AppSettings.ADMIN_DISPLAY_NAME} · SĐT / Zalo: ${AppSettings.ADMIN_PHONE}."
            )),
            GuideItem("2. Tổng quan & 4 thẻ trạng thái", listOf(
                "Chưa học: thẻ mới chưa ôn lần nào.",
                "Đang học: đã trả lời đúng 1–2 lần (chu kỳ < 7 ngày).",
                "Cần ôn lại: trả lời sai hoặc đã tới lịch ôn.",
                "Đã thuộc: vững chắc (chu kỳ >= 7 ngày)."
            )),
            GuideItem("3. Ôn tập thông minh (6 chế độ)", listOf(
                "Flashcard, Trắc nghiệm, Nghe hiểu, Điền từ, Kết hợp và Ghép thẻ.",
                "Trả lời đúng ở Trắc nghiệm/Nghe hiểu/Điền từ tự chuyển câu sau 1 giây.",
                "Mỗi bộ thẻ hiển thị dòng Lần ôn gần nhất để bạn dễ ưu tiên bộ lâu chưa học."
            )),
            GuideItem("4. Phân tích Kanji (Bộ thủ, On/Kun, Mẹo nhớ)", listOf(
                "Bấm biểu tượng 漢 trên thẻ ở Tổng quan, Thư viện, Từ điển hoặc Luyện viết để xem chi tiết.",
                "Kết quả được lưu cache trên Server Cơ sở dữ liệu để mở lại tức thì."
            )),
            GuideItem("5. Giải bài tập AI & Nhập AI", listOf(
                "Tab Giải bài AI: chọn ảnh chụp đề bài hoặc dán câu hỏi để AI giải ngắn gọn và đánh dấu xanh đáp án.",
                "Tab Nhập AI: quét ảnh bài học Kanji tự trích xuất cả chữ Kanji đơn (kèm On/Kun) và từ ghép."
            )),
            GuideItem("6. Luyện viết Kana/Kanji & Pomodoro", listOf(
                "Luyện viết bằng ngón tay trên ô lưới chữ thập; chấm điểm chặt chẽ (tô kín ô sẽ bị trừ điểm).",
                "Mở Pomodoro từ thanh trên cùng hoặc menu để hẹn giờ 25p / 50p / Nghỉ 5p / 15p và theo dõi mục tiêu ngày."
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
            Text("📘 Hướng dẫn sử dụng", style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold)
        }
        item {
            OutlinedTextField(
                value = search,
                onValueChange = { search = it },
                label = { Text("Tìm kiếm hướng dẫn...") },
                singleLine = true,
                modifier = Modifier.fillMaxWidth()
            )
        }
        items(filtered) { sec ->
            Card(shape = RoundedCornerShape(16.dp), colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surface)) {
                Column(modifier = Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    Text(sec.title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.primary)
                    sec.bullets.forEach { b ->
                        Text("• $b", style = MaterialTheme.typography.bodyMedium)
                    }
                }
            }
        }
    }
}
