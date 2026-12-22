package com.mangecosystem.mangjp.ui.screens

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.AddPhotoAlternate
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.ContentCopy
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.mangecosystem.mangjp.core.AppSettings
import com.mangecosystem.mangjp.core.GeminiParserService
import com.mangecosystem.mangjp.core.ImageAttachment
import kotlinx.coroutines.launch
import java.io.ByteArrayOutputStream

@Composable
fun ExerciseSolverScreen(
    settings: AppSettings,
    onShowToast: (String, Boolean) -> Unit
) {
    val context = LocalContext.current
    val clipboard = LocalClipboardManager.current
    val scope = rememberCoroutineScope()

    var inputText by remember { mutableStateOf("") }
    var selectedFocus by remember { mutableStateOf("Tự động nhận diện") }
    val images = remember { mutableStateListOf<Pair<ImageAttachment, Bitmap>>() }
    var isSolving by remember { mutableStateOf(false) }
    var solution by remember { mutableStateOf("") }

    val focusOptions = listOf(
        "Tự động nhận diện",
        "Trắc nghiệm & Ngữ pháp",
        "Kanji & Từ vựng",
        "Đọc hiểu & Dịch câu"
    )

    val imagePicker = rememberLauncherForActivityResult(ActivityResultContracts.GetMultipleContents()) { uris ->
        uris.forEach { uri ->
            runCatching {
                val bytes = context.contentResolver.openInputStream(uri)?.use { it.readBytes() } ?: return@forEach
                val bmp = BitmapFactory.decodeByteArray(bytes, 0, bytes.size) ?: return@forEach
                val scaled = if (bmp.width > 1280) {
                    val ratio = 1280f / bmp.width
                    Bitmap.createScaledBitmap(bmp, 1280, (bmp.height * ratio).toInt().coerceAtLeast(1), true)
                } else bmp
                val out = ByteArrayOutputStream()
                scaled.compress(Bitmap.CompressFormat.JPEG, 82, out)
                images.add(ImageAttachment(out.toByteArray(), "image/jpeg") to scaled)
            }
        }
    }

    LazyColumn(
        modifier = Modifier
            .fillMaxSize()
            .imePadding(),
        contentPadding = PaddingValues(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        item {
            Text("🧠 Giải bài tập AI", style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold)
            Text(
                "Chọn ảnh đề bài hoặc dán câu hỏi tiếng Nhật để AI giải ngắn gọn và đánh dấu rõ đáp án.",
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant
            )
        }

        item {
            Row(
                modifier = Modifier.horizontalScroll(rememberScrollState()),
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                focusOptions.forEach { opt ->
                    FilterChip(
                        selected = selectedFocus == opt,
                        onClick = { selectedFocus = opt },
                        label = { Text(opt) }
                    )
                }
            }
        }

        item {
            Card(shape = RoundedCornerShape(16.dp), colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surface)) {
                Column(modifier = Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    OutlinedTextField(
                        value = inputText,
                        onValueChange = { inputText = it },
                        label = { Text("Dán hoặc gõ đề bài") },
                        minLines = 3,
                        maxLines = 6,
                        modifier = Modifier.fillMaxWidth()
                    )

                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                        FilledTonalButton(onClick = { imagePicker.launch("image/*") }, modifier = Modifier.weight(1f)) {
                            Icon(Icons.Rounded.AddPhotoAlternate, contentDescription = null, modifier = Modifier.size(18.dp))
                            Spacer(Modifier.width(6.dp))
                            Text("Chọn ảnh (${images.size})")
                        }
                        FilledTonalButton(
                            onClick = {
                                inputText = ""
                                images.clear()
                            }
                        ) {
                            Icon(Icons.Rounded.DeleteOutline, contentDescription = "Xóa")
                        }
                    }

                    if (images.isNotEmpty()) {
                        Row(
                            modifier = Modifier.horizontalScroll(rememberScrollState()),
                            horizontalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            images.forEachIndexed { idx, (_, bmp) ->
                                Box(modifier = Modifier.size(72.dp)) {
                                    Image(
                                        bitmap = bmp.asImageBitmap(),
                                        contentDescription = null,
                                        contentScale = ContentScale.Crop,
                                        modifier = Modifier
                                            .fillMaxSize()
                                            .clip(RoundedCornerShape(10.dp))
                                    )
                                    IconButton(
                                        onClick = { images.removeAt(idx) },
                                        modifier = Modifier
                                            .align(Alignment.TopEnd)
                                            .size(22.dp)
                                            .clip(RoundedCornerShape(11.dp))
                                            .background(Color.Black.copy(alpha = 0.6f))
                                    ) {
                                        Icon(Icons.Rounded.Close, contentDescription = "Bỏ", tint = Color.White, modifier = Modifier.size(14.dp))
                                    }
                                }
                            }
                        }
                    }

                    Button(
                        onClick = {
                            if (inputText.isBlank() && images.isEmpty()) {
                                onShowToast("Hãy nhập đề bài hoặc chọn ảnh trước.", false)
                                return@Button
                            }
                            scope.launch {
                                isSolving = true
                                val focus = if (selectedFocus == "Tự động nhận diện") null else selectedFocus
                                val (res, err) = GeminiParserService.solveExercise(
                                    settings.geminiApiKey,
                                    settings.geminiModel,
                                    inputText,
                                    images.map { it.first },
                                    focus
                                )
                                isSolving = false
                                if (res != null) {
                                    solution = res
                                    onShowToast("✨ Đã giải xong bài tập!", true)
                                } else {
                                    onShowToast(err ?: "Không giải được bài tập.", false)
                                }
                            }
                        },
                        enabled = !isSolving,
                        modifier = Modifier.fillMaxWidth().height(48.dp),
                        shape = RoundedCornerShape(12.dp)
                    ) {
                        if (isSolving) {
                            CircularProgressIndicator(modifier = Modifier.size(18.dp), strokeWidth = 2.dp, color = MaterialTheme.colorScheme.onPrimary)
                            Spacer(Modifier.width(8.dp))
                            Text("Đang giải bài...")
                        } else {
                            Icon(Icons.Rounded.AutoAwesome, contentDescription = null, modifier = Modifier.size(18.dp))
                            Spacer(Modifier.width(6.dp))
                            Text("Giải bài bằng AI", fontWeight = FontWeight.Bold)
                        }
                    }
                }
            }
        }

        if (solution.isNotBlank()) {
            item {
                Card(shape = RoundedCornerShape(16.dp), colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surface)) {
                    Column(modifier = Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                            Text("📝 Lời giải chi tiết", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold)
                            IconButton(onClick = {
                                clipboard.setText(AnnotatedString(solution))
                                onShowToast("📋 Đã sao chép lời giải!", true)
                            }) {
                                Icon(Icons.Rounded.ContentCopy, contentDescription = "Sao chép")
                            }
                        }

                        SelectionContainer {
                            Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                                solution.replace("\r\n", "\n").split("\n").forEach { raw ->
                                    val line = raw.trim()
                                    if (line.isBlank()) return@forEach
                                    when {
                                        line.startsWith("📌") || Regex("^(I|II|III|IV|V|\\d+)\\.\\s+").containsMatchIn(line) -> {
                                            Text(
                                                line,
                                                fontWeight = FontWeight.Bold,
                                                fontSize = 15.sp,
                                                color = MaterialTheme.colorScheme.primary,
                                                modifier = Modifier.padding(top = 6.dp)
                                            )
                                        }
                                        Regex("^(Câu|Bài)\\s+\\d+", RegexOption.IGNORE_CASE).containsMatchIn(line) -> {
                                            Text(
                                                line,
                                                fontWeight = FontWeight.Bold,
                                                fontSize = 14.5.sp,
                                                color = MaterialTheme.colorScheme.primary,
                                                modifier = Modifier.padding(top = 6.dp)
                                            )
                                        }
                                        Regex("^[-•]\\s*(Đáp án đúng|Đáp án)\\s*:", RegexOption.IGNORE_CASE).containsMatchIn(line) -> {
                                            Surface(
                                                shape = RoundedCornerShape(8.dp),
                                                color = Color(0xFF10B981).copy(alpha = 0.16f),
                                                modifier = Modifier.fillMaxWidth()
                                            ) {
                                                Text(
                                                    "✓ ${line.trimStart('-', '•', ' ')}",
                                                    modifier = Modifier.padding(horizontal = 10.dp, vertical = 6.dp),
                                                    fontWeight = FontWeight.Bold,
                                                    color = Color(0xFF10B981)
                                                )
                                            }
                                        }
                                        else -> {
                                            Text(line, style = MaterialTheme.typography.bodyMedium)
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}
