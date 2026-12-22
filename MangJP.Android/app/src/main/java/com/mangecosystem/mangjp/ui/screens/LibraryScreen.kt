package com.mangecosystem.mangjp.ui.screens

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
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
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.VolumeUp
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.Bolt
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material.icons.rounded.Edit
import androidx.compose.material.icons.rounded.ExpandLess
import androidx.compose.material.icons.rounded.ExpandMore
import androidx.compose.material.icons.rounded.Extension
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Quiz
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.Style
import androidx.compose.material3.Button
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.mangecosystem.mangjp.core.MangJpDatabase
import com.mangecosystem.mangjp.core.MasteryStatus
import com.mangecosystem.mangjp.core.StudyDeck
import com.mangecosystem.mangjp.core.StudyItem
import com.mangecosystem.mangjp.core.VietnameseSearchHelper
import com.mangecosystem.mangjp.core.toDisplayName
import com.mangecosystem.mangjp.ui.StudyMode
import com.mangecosystem.mangjp.ui.components.ConfirmDialog
import com.mangecosystem.mangjp.ui.components.MangPillChip
import com.mangecosystem.mangjp.ui.components.MangPrimaryButton
import com.mangecosystem.mangjp.ui.components.MangTextField
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

private enum class LibraryViewMode { Decks, Words }

@Composable
fun LibraryScreen(
    db: MangJpDatabase,
    selectedDeckId: String?,
    onSelectDeck: (String) -> Unit,
    onStartStudy: (StudyDeck, StudyMode) -> Unit,
    onSmartReview: () -> Unit,
    onDeleteDeck: (StudyDeck) -> Unit,
    onDeleteItem: (StudyItem) -> Unit,
    onSpeak: (String) -> Unit,
    onGoToImport: () -> Unit
) {
    val now = System.currentTimeMillis()
    var viewMode by remember { mutableStateOf(LibraryViewMode.Decks) }
    var searchQuery by remember { mutableStateOf("") }
    var activeFilter by remember { mutableStateOf("All") }
    var expandedDeckId by remember { mutableStateOf<String?>(null) }
    var deckToDelete by remember { mutableStateOf<StudyDeck?>(null) }

    val filteredDecks = remember(db.decks, searchQuery) {
        val sorted = db.decks.sortedByDescending { it.createdAtMillis }
        if (searchQuery.isBlank()) sorted
        else sorted.filter { VietnameseSearchHelper.matchesQuery(searchQuery, it.title, it.category.toDisplayName()) }
    }

    val filteredItems = remember(db.items, selectedDeckId, searchQuery, activeFilter) {
        val base = if (searchQuery.isBlank() && activeFilter == "All" && selectedDeckId != null) {
            db.items.filter { it.deckId == selectedDeckId }
        } else {
            db.items
        }
        val byStatus = when (activeFilter) {
            "Forgotten" -> base.filter { it.isForgotten }
            "Due" -> base.filter { it.isDueForReview(now) }
            "New" -> base.filter { it.status == MasteryStatus.New }
            "Mastered" -> base.filter { it.status == MasteryStatus.Mastered }
            else -> base
        }
        if (searchQuery.isBlank()) byStatus
        else byStatus.filter { VietnameseSearchHelper.matchesQuery(searchQuery, it.term, it.reading, it.meaning, it.note) }
    }

    val dateFormat = remember { SimpleDateFormat("dd/MM/yyyy", Locale("vi", "VN")) }

    LazyColumn(
        modifier = Modifier.fillMaxSize(),
        contentPadding = PaddingValues(horizontal = 16.dp, vertical = 14.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        // 1. Clean Search + Import Row
        item {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Box(modifier = Modifier.weight(1f)) {
                    MangTextField(
                        value = searchQuery,
                        onValueChange = { searchQuery = it },
                        placeholder = if (viewMode == LibraryViewMode.Decks) "Tìm bộ từ..." else "Tìm từ vựng / nghĩa...",
                        leadingIcon = Icons.Rounded.Search
                    )
                }
                FilledTonalButton(
                    onClick = onGoToImport,
                    modifier = Modifier.height(50.dp),
                    shape = RoundedCornerShape(12.dp),
                    contentPadding = PaddingValues(horizontal = 12.dp)
                ) {
                    Icon(Icons.Rounded.AutoAwesome, contentDescription = "Nhập AI", modifier = Modifier.size(18.dp))
                    Spacer(Modifier.width(4.dp))
                    Text("Nhập", fontWeight = FontWeight.Bold, maxLines = 1)
                }
            }
        }

        // 2. Clean Segmented Switch: Bộ từ | Từ vựng (no giant endless wall!)
        item {
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = MaterialTheme.colorScheme.surfaceVariant,
                modifier = Modifier.fillMaxWidth()
            ) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(4.dp),
                    horizontalArrangement = Arrangement.spacedBy(4.dp)
                ) {
                    SegmentTab(
                        label = "Bộ từ (${db.decks.size})",
                        selected = viewMode == LibraryViewMode.Decks,
                        onClick = { viewMode = LibraryViewMode.Decks },
                        modifier = Modifier.weight(1f)
                    )
                    SegmentTab(
                        label = "Danh sách thẻ (${db.items.size})",
                        selected = viewMode == LibraryViewMode.Words,
                        onClick = { viewMode = LibraryViewMode.Words },
                        modifier = Modifier.weight(1f)
                    )
                }
            }
        }

        if (viewMode == LibraryViewMode.Decks) {
            if (filteredDecks.isEmpty()) {
                item {
                    Surface(
                        shape = RoundedCornerShape(16.dp),
                        color = MaterialTheme.colorScheme.surface,
                        border = BorderStroke(0.75.dp, MaterialTheme.colorScheme.outline)
                    ) {
                        Column(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(24.dp),
                            horizontalAlignment = Alignment.CenterHorizontally,
                            verticalArrangement = Arrangement.spacedBy(10.dp)
                        ) {
                            Text("Chưa có bộ từ nào", fontWeight = FontWeight.Bold, fontSize = 15.sp)
                            Text(
                                "Dùng Nhập AI để quét ảnh/văn bản thành bộ từ đầu tiên.",
                                fontSize = 13.sp,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                            MangPrimaryButton(text = "Nhập bằng AI", icon = Icons.Rounded.AutoAwesome, onClick = onGoToImport)
                        }
                    }
                }
            } else {
                items(filteredDecks, key = { it.id }) { deck ->
                    val deckItems = db.items.filter { it.deckId == deck.id }
                    val mastered = deckItems.count { it.status == MasteryStatus.Mastered }
                    val progress = if (deckItems.isEmpty()) 0f else mastered.toFloat() / deckItems.size
                    val pct = (progress * 100).toInt()
                    val lastReviewMillis = deckItems.mapNotNull { it.lastReviewedAtMillis }.maxOrNull()
                    val lastReviewText = if (lastReviewMillis != null && lastReviewMillis > 0L) {
                        "Lần ôn gần nhất: ${dateFormat.format(Date(lastReviewMillis))}"
                    } else {
                        "Chưa ôn lần nào"
                    }
                    val expanded = expandedDeckId == deck.id

                    Surface(
                        shape = RoundedCornerShape(16.dp),
                        color = MaterialTheme.colorScheme.surface,
                        border = BorderStroke(
                            if (deck.id == selectedDeckId) 1.25.dp else 0.75.dp,
                            if (deck.id == selectedDeckId) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.outline
                        ),
                        modifier = Modifier
                            .fillMaxWidth()
                            .clickable { onSelectDeck(deck.id) }
                    ) {
                        Column(
                            modifier = Modifier.padding(14.dp),
                            verticalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                horizontalArrangement = Arrangement.SpaceBetween,
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Text(
                                    text = deck.title,
                                    fontWeight = FontWeight.Bold,
                                    fontSize = 15.5.sp,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis,
                                    modifier = Modifier.weight(1f)
                                )
                                Spacer(Modifier.width(8.dp))
                                Surface(
                                    shape = RoundedCornerShape(8.dp),
                                    color = MaterialTheme.colorScheme.surfaceVariant
                                ) {
                                    Text(
                                        text = deck.category.toDisplayName(),
                                        fontSize = 11.sp,
                                        fontWeight = FontWeight.SemiBold,
                                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                                        modifier = Modifier.padding(horizontal = 8.dp, vertical = 3.dp)
                                    )
                                }
                            }

                            Text(
                                text = "${deckItems.size} thẻ · $mastered thuộc ($pct%) · $lastReviewText",
                                fontSize = 12.sp,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )

                            LinearProgressIndicator(
                                progress = { progress },
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .height(5.dp)
                                    .clip(RoundedCornerShape(999.dp)),
                                color = MaterialTheme.colorScheme.primary,
                                trackColor = MaterialTheme.colorScheme.surfaceVariant
                            )

                            // Clean primary action + expandable secondary modes
                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                horizontalArrangement = Arrangement.spacedBy(8.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Button(
                                    onClick = { onStartStudy(deck, StudyMode.Flashcard) },
                                    modifier = Modifier
                                        .weight(1f)
                                        .height(40.dp),
                                    shape = RoundedCornerShape(10.dp),
                                    contentPadding = PaddingValues(horizontal = 12.dp)
                                ) {
                                    Icon(Icons.Rounded.PlayArrow, contentDescription = null, modifier = Modifier.size(18.dp))
                                    Spacer(Modifier.width(4.dp))
                                    Text("Học ngay", fontWeight = FontWeight.Bold, fontSize = 13.5.sp)
                                }
                                FilledTonalButton(
                                    onClick = { expandedDeckId = if (expanded) null else deck.id },
                                    modifier = Modifier.height(40.dp),
                                    shape = RoundedCornerShape(10.dp),
                                    contentPadding = PaddingValues(horizontal = 10.dp)
                                ) {
                                    Text("Chế độ", fontSize = 12.5.sp, fontWeight = FontWeight.SemiBold)
                                    Icon(
                                        if (expanded) Icons.Rounded.ExpandLess else Icons.Rounded.ExpandMore,
                                        contentDescription = null,
                                        modifier = Modifier.size(18.dp)
                                    )
                                }
                                IconButton(
                                    onClick = { deckToDelete = deck },
                                    modifier = Modifier.size(38.dp)
                                ) {
                                    Icon(
                                        Icons.Rounded.DeleteOutline,
                                        contentDescription = "Xóa bộ từ",
                                        tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                        modifier = Modifier.size(19.dp)
                                    )
                                }
                            }

                            AnimatedVisibility(visible = expanded) {
                                Row(
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .padding(top = 4.dp)
                                        .horizontalScroll(rememberScrollState()),
                                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                                ) {
                                    MangPillChip("Flashcard", false, { onStartStudy(deck, StudyMode.Flashcard) }, icon = Icons.Rounded.Style)
                                    MangPillChip("Trắc nghiệm", false, { onStartStudy(deck, StudyMode.MultipleChoice) }, icon = Icons.Rounded.Quiz)
                                    MangPillChip("Điền từ", false, { onStartStudy(deck, StudyMode.Written) }, icon = Icons.Rounded.Edit)
                                    MangPillChip("Kết hợp", false, { onStartStudy(deck, StudyMode.Combined) }, icon = Icons.Rounded.Bolt)
                                    MangPillChip("Ghép thẻ", false, { onStartStudy(deck, StudyMode.Match) }, icon = Icons.Rounded.Extension)
                                }
                            }
                        }
                    }
                }
            }
        } else {
            // Words View with Status Filter Chips
            item {
                Row(
                    modifier = Modifier.horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    listOf(
                        "All" to "Tất cả",
                        "Forgotten" to "Chưa nhớ",
                        "Due" to "Đến hạn",
                        "New" to "Mới",
                        "Mastered" to "Đã thuộc"
                    ).forEach { (key, label) ->
                        MangPillChip(
                            label = label,
                            selected = activeFilter == key,
                            onClick = { activeFilter = key }
                        )
                    }
                }
            }

            if (filteredItems.isEmpty()) {
                item {
                    Text(
                        text = "Không có thẻ nào khớp bộ lọc.",
                        fontSize = 13.5.sp,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                        modifier = Modifier.padding(vertical = 12.dp)
                    )
                }
            } else {
                items(filteredItems, key = { it.id }) { item ->
                    Surface(
                        shape = RoundedCornerShape(14.dp),
                        color = MaterialTheme.colorScheme.surface,
                        border = BorderStroke(0.75.dp, MaterialTheme.colorScheme.outline)
                    ) {
                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(start = 14.dp, end = 6.dp, top = 10.dp, bottom = 10.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Column(modifier = Modifier.weight(1f)) {
                                val top = if (item.reading.isBlank() || item.reading == item.term) item.term else "${item.term} (${item.reading})"
                                Text(top, fontWeight = FontWeight.Bold, fontSize = 14.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                Text(item.meaning, fontSize = 13.sp, color = MaterialTheme.colorScheme.onSurfaceVariant, maxLines = 2, overflow = TextOverflow.Ellipsis)
                                if (item.note.isNotBlank()) {
                                    Text(item.note, fontSize = 11.5.sp, color = MaterialTheme.colorScheme.primary, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                }
                            }
                            IconButton(onClick = { onSpeak(item.reading.ifBlank { item.term }) }, modifier = Modifier.size(38.dp)) {
                                Icon(Icons.AutoMirrored.Rounded.VolumeUp, contentDescription = "Nghe", tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(19.dp))
                            }
                            IconButton(onClick = { onDeleteItem(item) }, modifier = Modifier.size(38.dp)) {
                                Icon(Icons.Rounded.Close, contentDescription = "Xóa thẻ", tint = MaterialTheme.colorScheme.onSurfaceVariant, modifier = Modifier.size(18.dp))
                            }
                        }
                    }
                }
            }
        }
    }

    deckToDelete?.let { deck ->
        ConfirmDialog(
            title = "Xóa bộ từ",
            message = "Bạn có chắc muốn xóa bộ \"${deck.title}\"?",
            confirmText = "Xóa",
            onConfirm = {
                onDeleteDeck(deck)
                deckToDelete = null
            },
            onDismiss = { deckToDelete = null }
        )
    }
}

@Composable
private fun SegmentTab(
    label: String,
    selected: Boolean,
    onClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    Surface(
        modifier = modifier
            .clip(RoundedCornerShape(9.dp))
            .clickable(onClick = onClick),
        shape = RoundedCornerShape(9.dp),
        color = if (selected) MaterialTheme.colorScheme.surface else MaterialTheme.colorScheme.surfaceVariant,
        shadowElevation = if (selected) 1.dp else 0.dp
    ) {
        Box(
            modifier = Modifier.padding(vertical = 9.dp),
            contentAlignment = Alignment.Center
        ) {
            Text(
                text = label,
                fontSize = 13.sp,
                fontWeight = if (selected) FontWeight.Bold else FontWeight.Medium,
                color = if (selected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis
            )
        }
    }
}
