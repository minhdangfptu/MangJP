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
        Surface(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 32.dp),
            color = MaterialTheme.colorScheme.surface,
            border = BorderStroke(0.75.dp, MaterialTheme.colorScheme.outline)
        ) {
            Column(
                modifier = Modifier.padding(28.dp),
                horizontalAlignment = Alignment.CenterHorizontally
            ) {
                Image(
                    painter = painterResource(R.drawable.mangjp_logo),
                    contentDescription = "MăngJP Logo",
                    modifier = Modifier.size(72.dp)
                )
                Spacer(Modifier.height(14.dp))
                Text(
                    text = "MăngJP",
                    fontSize = 24.sp,
                    fontWeight = FontWeight.Bold,
                    color = MaterialTheme.colorScheme.onSurface
                )
                Spacer(Modifier.height(4.dp))
                Text(
                    text = "Phát triển bởi Minh Đặng - Phiên bản MDJP_Ver_1.12.11",
                    fontSize = 12.sp,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    textAlign = TextAlign.Center
                )
                Spacer(Modifier.height(18.dp))
                LinearProgressIndicator(
                    modifier = Modifier
                        .fillMaxWidth(0.75f)
                        .height(4.dp),
                    color = MaterialTheme.colorScheme.primary,
                    trackColor = MaterialTheme.colorScheme.surfaceVariant
                )
                Spacer(Modifier.height(10.dp))
                Text(
                    text = "Đang tải...",
                    fontSize = 13.sp,
                    fontWeight = FontWeight.SemiBold,
                    color = MaterialTheme.colorScheme.primary
                )
            }
        }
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
            "• Học tiếng Nhật phong cách Quizlet Premium thuộc Măng Ecosystem.",
            "• Đồng bộ dữ liệu hai chiều với bản Windows qua MongoDB Atlas.",
            "• Tìm kiếm tiếng Việt không dấu cực nhanh."
        )),
        Triple("✨", "Nhập bài học bằng Gemini AI & Thủ công", listOf(
            "• Dán văn bản thô hoặc chọn ảnh chụp sách/màn hình.",
            "• Gemini AI tự động tách Từ vựng, Kanji, Ngữ pháp & Ví dụ.",
            "• Hỗ trợ chuyển Romaji ↔ Hiragana / Katakana / Kanji."
        )),
        Triple("🎯", "Đấu trường Học 5 chế độ", listOf(
            "• 🃏 Flashcard: Chạm lật thẻ, phát âm tiếng Nhật, tự chấm SRS.",
            "• 🔘 Trắc nghiệm & ✍ Điền từ: Phản xạ nhanh, chấm đáp án tức thì.",
            "• ⚡ Kết hợp (Learn Mode) & 🎮 Ghép thẻ tốc độ."
        )),
        Triple("🔔", "Ghi chép, Lịch học & Spaced Repetition", listOf(
            "• Ghi chép bài học kèm link hỗ trợ, tài liệu chuẩn bị, BTVN.",
            "• Quản lý lịch học theo ngày và nhận thông báo nhắc ôn từ vựng.",
            "• Bấm '⚡ Ôn tập thông minh' để giải quyết từ chưa nhớ & đến hạn."
        ))
    )

    var step by remember { mutableIntStateOf(0) }
    var apiKey by remember { mutableStateOf(initialApiKey) }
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
                    TextButton(onClick = { onComplete(apiKey.takeIf { it.isNotBlank() }) }) {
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

                if (step == 1) {
                    Spacer(Modifier.height(10.dp))
                    OutlinedTextField(
                        value = apiKey,
                        onValueChange = { apiKey = it },
                        label = { Text("Gemini API Key (tuỳ chọn)") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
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
                            else onComplete(apiKey.takeIf { it.isNotBlank() })
                        }) {
                            Text(if (step == slides.size - 1) "Bắt đầu!" else "Tiếp theo")
                        }
                    }
                }
            }
        }
    }
}
