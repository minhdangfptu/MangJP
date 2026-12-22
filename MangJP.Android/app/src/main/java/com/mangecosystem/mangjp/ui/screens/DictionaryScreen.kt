package com.mangecosystem.mangjp.ui.screens

import androidx.compose.foundation.layout.Arrangement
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
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.BookmarkAdd
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.VolumeUp
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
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
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.mangecosystem.mangjp.core.AppSettings
import com.mangecosystem.mangjp.core.GeminiParserService
import com.mangecosystem.mangjp.core.StudyItem
import kotlinx.coroutines.launch

@Composable
fun DictionaryScreen(
    settings: AppSettings,
    existingItems: List<StudyItem>,
    onSaveWord: (StudyItem, String?, String?) -> Unit,
    onSpeak: (String, String?) -> Unit,
    onAnalyzeKanji: (String) -> Unit,
    onShowToast: (String, Boolean) -> Unit
) {
    val scope = rememberCoroutineScope()
    var query by remember { mutableStateOf("") }
    var isSearching by remember { mutableStateOf(false) }
    val results = remember { mutableStateListOf<StudyItem>() }

    LazyColumn(
        modifier = Modifier
            .fillMaxSize()
            .imePadding(),
        contentPadding = PaddingValues(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        item {
            Text("📖 Từ điển Nhật - Việt", style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold)
            Text(
                "Tra từ bằng tiếng Nhật, Romaji hoặc nghĩa tiếng Việt và lưu thẳng vào bộ thẻ.",
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant
            )
        }

        item {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                OutlinedTextField(
                    value = query,
                    onValueChange = { query = it },
                    label = { Text("Nhập từ cần tra...") },
                    singleLine = true,
                    modifier = Modifier.weight(1f)
                )
                Button(
                    onClick = {
                        val clean = query.trim()
                        if (clean.isBlank()) return@Button
                        scope.launch {
                            isSearching = true
                            results.clear()
                            val aiRes = GeminiParserService.parseWithGemini(
                                settings.geminiApiKey,
                                settings.geminiModel,
                                "Tra từ điển Nhật-Việt cho từ '$clean'. Trả tối đa 4 mục chính xác nhất (term, reading hiragana, meaning tiếng Việt rõ, note ngắn).",
                                emptyList()
                            )
                            isSearching = false
                            if (aiRes.success) {
                                results.addAll(aiRes.items.take(4))
                            } else {
                                onShowToast(aiRes.errorMessage ?: "Không tìm thấy kết quả.", false)
                            }
                        }
                    },
                    enabled = !isSearching,
                    shape = RoundedCornerShape(12.dp),
                    modifier = Modifier.height(54.dp)
                ) {
                    if (isSearching) CircularProgressIndicator(modifier = Modifier.size(18.dp), strokeWidth = 2.dp, color = MaterialTheme.colorScheme.onPrimary)
                    else Icon(Icons.Rounded.Search, contentDescription = "Tra từ")
                }
            }
        }

        if (results.isEmpty() && !isSearching) {
            item {
                Card(
                    shape = RoundedCornerShape(16.dp),
                    colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surfaceVariant)
                ) {
                    Text(
                        "Nhập từ khóa phía trên rồi bấm nút kính lúp để tra cứu.",
                        modifier = Modifier.padding(16.dp),
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                }
            }
        }

        items(results, key = { it.id }) { item ->
            val exists = existingItems.any { it.term.equals(item.term, ignoreCase = true) }
            Card(shape = RoundedCornerShape(16.dp), colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surface)) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(14.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = if (item.reading.isBlank() || item.reading == item.term) item.term else "${item.term} (${item.reading})",
                            style = MaterialTheme.typography.titleMedium,
                            fontWeight = FontWeight.Bold
                        )
                        Text(item.meaning, style = MaterialTheme.typography.bodyMedium)
                        if (item.note.isNotBlank()) {
                            Spacer(Modifier.height(2.dp))
                            Text(item.note, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
                        }
                    }
                    if (GeminiParserService.extractUniqueKanji(item.term).isNotEmpty()) {
                        IconButton(onClick = { onAnalyzeKanji(item.term) }) {
                            Text("漢", fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.primary)
                        }
                    }
                    IconButton(onClick = { onSpeak(item.term, item.reading) }) {
                        Icon(Icons.Rounded.VolumeUp, contentDescription = "Nghe", tint = MaterialTheme.colorScheme.primary)
                    }
                    IconButton(onClick = {
                        if (!exists) onSaveWord(item, null, null)
                        else onShowToast("Từ '${item.term}' đã có trong thư viện.", false)
                    }) {
                        Icon(
                            Icons.Rounded.BookmarkAdd,
                            contentDescription = "Lưu",
                            tint = if (exists) MaterialTheme.colorScheme.outline else MaterialTheme.colorScheme.primary
                        )
                    }
                }
            }
        }
    }
}
