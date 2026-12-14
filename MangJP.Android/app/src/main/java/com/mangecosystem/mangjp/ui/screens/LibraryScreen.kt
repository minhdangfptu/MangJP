package com.mangecosystem.mangjp.ui.screens

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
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
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.LibraryBooks
import androidx.compose.material.icons.automirrored.rounded.VolumeUp
import androidx.compose.material.icons.rounded.Alarm
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.Bolt
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material.icons.rounded.Edit
import androidx.compose.material.icons.rounded.EmojiEvents
import androidx.compose.material.icons.rounded.ErrorOutline
import androidx.compose.material.icons.rounded.Extension
import androidx.compose.material.icons.rounded.Layers
import androidx.compose.material.icons.rounded.Quiz
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.Style
import androidx.compose.material3.Icon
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
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.mangecosystem.mangjp.core.MangJpDatabase
import com.mangecosystem.mangjp.core.MasteryStatus
import com.mangecosystem.mangjp.core.SpacedRepetitionEngine
import com.mangecosystem.mangjp.core.StudyDeck
import com.mangecosystem.mangjp.core.StudyItem
import com.mangecosystem.mangjp.core.VietnameseSearchHelper
import com.mangecosystem.mangjp.ui.StudyMode
import com.mangecosystem.mangjp.ui.components.ConfirmDialog
import com.mangecosystem.mangjp.ui.components.MangCard
import com.mangecosystem.mangjp.ui.components.MangPillChip
import com.mangecosystem.mangjp.ui.components.MangPrimaryButton
import com.mangecosystem.mangjp.ui.components.MangSecondaryButton
import com.mangecosystem.mangjp.ui.components.MangSectionHeader
import com.mangecosystem.mangjp.ui.components.MangTextField
import com.mangecosystem.mangjp.ui.theme.MangColors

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
    val summary = remember(db.items) { SpacedRepetitionEngine.getDueSummary(db.items, now) }

    var searchQuery by remember { mutableStateOf("") }
    var activeFilter by remember { mutableStateOf("All") }
    var deckToDelete by remember { mutableStateOf<StudyDeck?>(null) }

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

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        // Smart Review Banner
        if (summary.totalDueCount > 0) {
            MangCard {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Box(
                        modifier = Modifier
                            .size(38.dp)
                            .clip(RoundedCornerShape(10.dp))
                            .background(MaterialTheme.colorScheme.primaryContainer),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            Icons.Rounded.Bolt,
                            contentDescription = null,
                            tint = MaterialTheme.colorScheme.primary,
                            modifier = Modifier.size(22.dp)
                        )
                    }
                    Spacer(Modifier.width(12.dp))
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = "${summary.forgottenCount} từ chưa nhớ · ${summary.memorizedDueCount} từ đến hạn",
                            fontWeight = FontWeight.Bold,
                            fontSize = 14.5.sp
                        )
                        Text(
                            text = "Spaced Repetition ưu tiên từ hay quên trước",
                            fontSize = 12.sp,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                    }
                }
                MangPrimaryButton(
                    text = "Bắt đầu ôn tập thông minh",
                    icon = Icons.Rounded.Bolt,
                    onClick = onSmartReview,
                    modifier = Modifier.fillMaxWidth()
                )
            }
        }

        // 4 Stat Cards (2x2 Grid)
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.fillMaxWidth()) {
            StatCard(
                label = "CHƯA NHỚ",
                value = "${summary.forgottenCount}",
                sub = "Học lại sau 10p",
                icon = Icons.Rounded.ErrorOutline,
                accentColor = MaterialTheme.colorScheme.primary,
                badgeBg = MaterialTheme.colorScheme.primaryContainer,
                modifier = Modifier.weight(1f)
            )
            StatCard(
                label = "ĐẾN HẠN",
                value = "${summary.memorizedDueCount}",
                sub = "Lịch SM-2",
                icon = Icons.Rounded.Alarm,
                accentColor = MangColors.WarningAmberLight,
                badgeBg = MangColors.WarningBgLight,
                modifier = Modifier.weight(1f)
            )
        }
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.fillMaxWidth()) {
            StatCard(
                label = "ĐÃ THUỘC",
                value = "${summary.masteredCount}",
                sub = "Chu kỳ ≥ 7 ngày",
                icon = Icons.Rounded.EmojiEvents,
                accentColor = MangColors.SuccessGreen,
                badgeBg = MangColors.SuccessBgLight,
                modifier = Modifier.weight(1f)
            )
            StatCard(
                label = "TỔNG THẺ",
                value = "${summary.totalCount}",
                sub = "Hôm nay: ${db.totalReviewsToday} lượt",
                icon = Icons.Rounded.Layers,
                accentColor = MangColors.BlueInfoLight,
                badgeBg = MangColors.BlueInfoBgLight,
                modifier = Modifier.weight(1f)
            )
        }

        // Search & Filter Chips
        MangCard(contentPadding = 12.dp) {
            MangTextField(
                value = searchQuery,
                onValueChange = { searchQuery = it },
                placeholder = "Tìm từ tiếng Nhật hoặc nghĩa (không dấu)...",
                leadingIcon = Icons.Rounded.Search
            )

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

        // Decks Section
        MangSectionHeader(
            title = "Bộ từ vựng (${db.decks.size})",
            icon = Icons.AutoMirrored.Rounded.LibraryBooks,
            trailing = {
                MangSecondaryButton(
                    text = "Nhập AI",
                    icon = Icons.Rounded.AutoAwesome,
                    onClick = onGoToImport
                )
            }
        )

        db.decks.sortedByDescending { it.createdAtMillis }.forEach { deck ->
            val deckItems = db.items.filter { it.deckId == deck.id }
            val mastered = deckItems.count { it.status == MasteryStatus.Mastered }
            val progress = if (deckItems.isEmpty()) 0f else mastered.toFloat() / deckItems.size
            val selected = deck.id == selectedDeckId

            MangCard(
                borderColor = if (selected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.outline,
                contentPadding = 14.dp,
                modifier = Modifier.clickable { onSelectDeck(deck.id) }
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = deck.title,
                        fontWeight = FontWeight.Bold,
                        fontSize = 15.sp,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.weight(1f)
                    )
                    Spacer(Modifier.width(8.dp))
                    Surface(
                        shape = RoundedCornerShape(999.dp),
                        color = MaterialTheme.colorScheme.primaryContainer
                    ) {
                        Text(
                            text = "${deckItems.size} thẻ · $mastered thuộc",
                            fontSize = 11.sp,
                            fontWeight = FontWeight.SemiBold,
                            color = MaterialTheme.colorScheme.primary,
                            modifier = Modifier.padding(horizontal = 8.dp, vertical = 3.dp)
                        )
                    }
                }

                LinearProgressIndicator(
                    progress = { progress },
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(5.dp)
                        .clip(RoundedCornerShape(999.dp)),
                    color = MaterialTheme.colorScheme.primary,
                    trackColor = MaterialTheme.colorScheme.surfaceVariant
                )

                Row(
                    modifier = Modifier.horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    MangPillChip("Flashcard", false, { onStartStudy(deck, StudyMode.Flashcard) }, icon = Icons.Rounded.Style)
                    MangPillChip("Trắc nghiệm", false, { onStartStudy(deck, StudyMode.MultipleChoice) }, icon = Icons.Rounded.Quiz)
                    MangPillChip("Điền từ", false, { onStartStudy(deck, StudyMode.Written) }, icon = Icons.Rounded.Edit)
                    MangPillChip("Kết hợp", false, { onStartStudy(deck, StudyMode.Combined) }, icon = Icons.Rounded.Bolt)
                    MangPillChip("Ghép thẻ", false, { onStartStudy(deck, StudyMode.Match) }, icon = Icons.Rounded.Extension)
                    Surface(
                        modifier = Modifier
                            .size(32.dp)
                            .clip(RoundedCornerShape(999.dp))
                            .clickable { deckToDelete = deck },
                        shape = RoundedCornerShape(999.dp),
                        color = MaterialTheme.colorScheme.primaryContainer
                    ) {
                        Box(contentAlignment = Alignment.Center) {
                            Icon(
                                Icons.Rounded.DeleteOutline,
                                contentDescription = "Xóa bộ từ",
                                tint = MaterialTheme.colorScheme.primary,
                                modifier = Modifier.size(16.dp)
                            )
                        }
                    }
                }
            }
        }

        // Items List
        Text(
            text = "Danh sách thẻ (${filteredItems.size})",
            fontSize = 15.sp,
            fontWeight = FontWeight.Bold,
            modifier = Modifier.padding(top = 4.dp)
        )

        filteredItems.forEach { item ->
            MangCard(contentPadding = 12.dp, cornerRadius = 14.dp) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(modifier = Modifier.weight(1f)) {
                        val top = if (item.reading.isBlank() || item.reading == item.term) item.term else "${item.term} (${item.reading})"
                        Text(top, fontWeight = FontWeight.Bold, fontSize = 14.5.sp)
                        Spacer(Modifier.height(2.dp))
                        Text(item.meaning, fontSize = 13.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                        if (item.note.isNotBlank()) {
                            Spacer(Modifier.height(3.dp))
                            Text(item.note, fontSize = 11.5.sp, color = MaterialTheme.colorScheme.primary)
                        }
                    }
                    Surface(
                        modifier = Modifier
                            .size(36.dp)
                            .clip(RoundedCornerShape(10.dp))
                            .clickable { onSpeak(item.reading.ifBlank { item.term }) },
                        shape = RoundedCornerShape(10.dp),
                        color = MaterialTheme.colorScheme.surfaceVariant
                    ) {
                        Box(contentAlignment = Alignment.Center) {
                            Icon(
                                Icons.AutoMirrored.Rounded.VolumeUp,
                                contentDescription = "Phát âm",
                                tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                modifier = Modifier.size(18.dp)
                            )
                        }
                    }
                    Spacer(Modifier.width(6.dp))
                    Surface(
                        modifier = Modifier
                            .size(36.dp)
                            .clip(RoundedCornerShape(10.dp))
                            .clickable { onDeleteItem(item) },
                        shape = RoundedCornerShape(10.dp),
                        color = MaterialTheme.colorScheme.surfaceVariant
                    ) {
                        Box(contentAlignment = Alignment.Center) {
                            Icon(
                                Icons.Rounded.Close,
                                contentDescription = "Xóa thẻ",
                                tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                modifier = Modifier.size(17.dp)
                            )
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
private fun StatCard(
    label: String,
    value: String,
    sub: String,
    icon: ImageVector,
    accentColor: Color,
    badgeBg: Color,
    modifier: Modifier = Modifier
) {
    MangCard(
        modifier = modifier,
        cornerRadius = 14.dp,
        contentPadding = 12.dp
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text(
                text = label,
                fontSize = 10.5.sp,
                fontWeight = FontWeight.Bold,
                letterSpacing = 0.4.sp,
                color = MaterialTheme.colorScheme.onSurfaceVariant
            )
            Box(
                modifier = Modifier
                    .size(26.dp)
                    .clip(RoundedCornerShape(7.dp))
                    .background(badgeBg),
                contentAlignment = Alignment.Center
            ) {
                Icon(icon, contentDescription = null, tint = accentColor, modifier = Modifier.size(15.dp))
            }
        }
        Text(
            text = value,
            fontSize = 23.sp,
            fontWeight = FontWeight.Bold,
            color = accentColor
        )
        Text(
            text = sub,
            fontSize = 11.sp,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis
        )
    }
}
