package com.mangecosystem.mangjp.ui.components

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import com.mangecosystem.mangjp.R

@Composable
fun SplashScreen() {
    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(MaterialTheme.colorScheme.background),
        contentAlignment = Alignment.Center
    ) {
        Column(
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            Image(
                painter = painterResource(R.drawable.mangjp_logo),
                contentDescription = "MăngJP Logo",
                modifier = Modifier
                    .size(84.dp)
                    .clip(RoundedCornerShape(22.dp))
            )
            Text(
                text = "MăngJP",
                fontSize = 28.sp,
                fontWeight = FontWeight.ExtraBold,
                color = MaterialTheme.colorScheme.onBackground
            )
            androidx.compose.material3.CircularProgressIndicator(
                modifier = Modifier
                    .padding(top = 8.dp)
                    .size(26.dp),
                strokeWidth = 3.dp,
                color = MaterialTheme.colorScheme.primary
            )
        }
        Text(
            text = "MDJP_Ver_1.12.13",
            fontSize = 11.5.sp,
            fontWeight = FontWeight.Medium,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            modifier = Modifier
                .align(Alignment.BottomCenter)
                .padding(bottom = 36.dp)
        )
    }
}

@Composable
fun ConfirmDialog(
    title: String,
    message: String,
    confirmText: String = "Xác nhận",
    onConfirm: () -> Unit,
    onDismiss: () -> Unit
) {
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = MaterialTheme.colorScheme.surface,
        title = { Text(title, fontWeight = FontWeight.Bold) },
        text = { Text(message, color = MaterialTheme.colorScheme.onSurfaceVariant) },
        confirmButton = {
            Button(
                onClick = onConfirm,
                colors = ButtonDefaults.buttonColors(containerColor = MaterialTheme.colorScheme.primary)
            ) {
                Text(confirmText)
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) {
                Text("Hủy", color = MaterialTheme.colorScheme.onSurfaceVariant)
            }
        }
    )
}

@Composable
fun OnboardingDialog(
    initialApiKey: String,
    onComplete: (String?) -> Unit
) {
    val slides = listOf(
        Triple("🌸", "Chào mừng đến với MăngJP", listOf(
            "• Học tiếng Nhật thông minh với Flashcard, Trắc nghiệm, Nghe hiểu & Luyện viết.",
            "• Tự động đồng bộ bộ thẻ, ghi chép và tiến độ học giữa điện thoại và máy tính.",
            "• Tìm kiếm tiếng Việt không dấu cực nhanh."
        )),
        Triple("✨", "Trợ lý AI tích hợp sẵn", listOf(
            "• Chụp ảnh hoặc chọn ảnh sách/slide để AI tự tạo bộ thẻ từ vựng, Kanji & ngữ pháp.",
            "• Từ có Kanji luôn ưu tiên cách đọc Hiragana/Katakana chuẩn.",
            "• Giải bài tập tiếng Nhật ngắn gọn, đánh dấu rõ đáp án đúng."
        )),
        Triple("🎯", "Ôn tập thông minh 6 chế độ", listOf(
            "• Flashcard lật 3D mượt mà, phát âm tiếng Nhật, tự chấm mức nhớ SRS.",
            "• Trắc nghiệm, Nghe hiểu, Điền từ, Kết hợp và Ghép thẻ tốc độ.",
            "• Bấm 'Ôn tập' ở thanh dưới cùng để học ngay từ đến hạn & từ yếu."
        )),
        Triple("🧭", "Điều hướng gọn gàng trên điện thoại", listOf(
            "• 5 tab dưới cùng: Hôm nay · Thư viện · Ôn tập · Từ điển · Thêm.",
            "• Vào 'Thêm' để mở Luyện viết, Giải bài AI, Nhập AI, Ghi chép, Lịch học & Cài đặt.",
            "• Không cần cấu hình kỹ thuật — đăng nhập và học ngay!"
        ))
    )

    var step by remember { mutableIntStateOf(0) }
    val (icon, title, bullets) = slides[step]

    Dialog(onDismissRequest = { onComplete(null) }) {
        Surface(
            shape = RoundedCornerShape(18.dp),
            color = MaterialTheme.colorScheme.surface,
            border = BorderStroke(0.75.dp, MaterialTheme.colorScheme.outline)
        ) {
            Column(modifier = Modifier.padding(20.dp)) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Surface(
                        color = MaterialTheme.colorScheme.primaryContainer,
                        shape = RoundedCornerShape(8.dp)
                    ) {
                        Text(
                            text = "Bước ${step + 1} / ${slides.size}",
                            modifier = Modifier.padding(horizontal = 10.dp, vertical = 4.dp),
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.Bold,
                            color = MaterialTheme.colorScheme.onPrimaryContainer
                        )
                    }
                    TextButton(onClick = { onComplete(null) }) {
                        Text("Bỏ qua")
                    }
                }

                Spacer(Modifier.height(10.dp))
                Text(icon, fontSize = 32.sp)
                Spacer(Modifier.height(6.dp))
                Text(title, fontSize = 18.sp, fontWeight = FontWeight.Bold)
                Spacer(Modifier.height(10.dp))

                Surface(
                    color = MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.5f),
                    shape = RoundedCornerShape(12.dp),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Column(modifier = Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                        bullets.forEach { b ->
                            Text(b, fontSize = 12.5.sp, color = MaterialTheme.colorScheme.onSurface)
                        }
                    }
                }

                Spacer(Modifier.height(16.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        repeat(slides.size) { idx ->
                            Box(
                                modifier = Modifier
                                    .width(if (idx == step) 18.dp else 8.dp)
                                    .height(8.dp)
                                    .clip(RoundedCornerShape(4.dp))
                                    .background(
                                        if (idx == step) MaterialTheme.colorScheme.primary
                                        else MaterialTheme.colorScheme.outline
                                    )
                            )
                        }
                    }

                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        if (step > 0) {
                            OutlinedButton(onClick = { step-- }) {
                                Text("Quay lại")
                            }
                        }
                        Button(onClick = {
                            if (step < slides.size - 1) step++
                            else onComplete(null)
                        }) {
                            Text(if (step == slides.size - 1) "Bắt đầu!" else "Tiếp theo")
                        }
                    }
                }
            }
        }
    }
}
