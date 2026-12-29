package com.mangecosystem.mangjp.ui.screens

import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.tween
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.defaultMinSize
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
import androidx.compose.material.icons.automirrored.rounded.ArrowForward
import androidx.compose.material.icons.automirrored.rounded.LibraryBooks
import androidx.compose.material.icons.automirrored.rounded.VolumeUp
import androidx.compose.material.icons.rounded.Bolt
import androidx.compose.material.icons.rounded.CenterFocusStrong
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.Edit
import androidx.compose.material.icons.rounded.EmojiEvents
import androidx.compose.material.icons.rounded.ErrorOutline
import androidx.compose.material.icons.rounded.Extension
import androidx.compose.material.icons.rounded.Headphones
import androidx.compose.material.icons.rounded.Quiz
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.Style
import androidx.compose.material.icons.rounded.Timer
import androidx.compose.material.icons.rounded.TouchApp
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableDoubleStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.mangecosystem.mangjp.core.GeminiParserService
import com.mangecosystem.mangjp.core.MultipleChoiceQuestion
import com.mangecosystem.mangjp.core.QuizEngine
import com.mangecosystem.mangjp.core.ReviewRating
import com.mangecosystem.mangjp.core.SpacedRepetitionEngine
import com.mangecosystem.mangjp.core.StudyDeck
import com.mangecosystem.mangjp.core.StudyItem
import com.mangecosystem.mangjp.ui.ArenaSessionState
import com.mangecosystem.mangjp.ui.StudyMode
import com.mangecosystem.mangjp.ui.components.MangCard
import com.mangecosystem.mangjp.ui.components.MangPillChip
import com.mangecosystem.mangjp.ui.components.MangPrimaryButton
import com.mangecosystem.mangjp.ui.components.MangSecondaryButton
import com.mangecosystem.mangjp.ui.components.MangSectionHeader
import com.mangecosystem.mangjp.ui.components.MangTextField
import com.mangecosystem.mangjp.ui.theme.MangColors
import kotlinx.coroutines.delay

@Composable
fun StudyArenaScreen(
    title: String,
    deck: StudyDeck?,
    items: List<StudyItem>,
    mode: StudyMode,
    sessions: Map<String, ArenaSessionState> = emptyMap(),
    onSaveSession: (String, ArenaSessionState) -> Unit = { _, _ -> },
    onSwitchMode: (StudyMode) -> Unit,
    onItemReviewed: (StudyItem, ReviewRating) -> Unit,
    onMatchBestTime: (StudyDeck, Double) -> Unit,
    onSpeak: (String) -> Unit,
    onAnalyzeKanji: (String) -> Unit = {},
    onBackToLibrary: () -> Unit
) {
    val sessionKey = "${deck?.id ?: title}|${mode.name}"
    val saved = remember(sessionKey) { sessions[sessionKey] }

    val queue = remember(items, mode) { items.toMutableList() }
    val wrongItems = remember(sessionKey, items) { mutableStateListOf<StudyItem>() }
    val combinedStages = remember(sessionKey, items) { mutableStateMapOf<String, Int>() }
    val resultsByIndex = remember(sessionKey) {
        mutableStateMapOf<Int, Boolean>().apply { saved?.resultsByIndex?.let { putAll(it) } }
    }

    var currentIndex by remember(sessionKey) { mutableIntStateOf(saved?.currentIndex?.coerceIn(0, (items.size - 1).coerceAtLeast(0)) ?: 0) }
    var correctCount by remember(sessionKey) { mutableIntStateOf(saved?.correctCount ?: 0) }
    var totalAttempts by remember(sessionKey) { mutableIntStateOf(saved?.totalAttempts ?: 0) }
    var isFinished by remember(sessionKey) { mutableStateOf(saved?.isFinished ?: false) }

    LaunchedEffect(currentIndex, correctCount, totalAttempts, isFinished, resultsByIndex.size, sessionKey) {
        onSaveSession(
            sessionKey,
            ArenaSessionState(
                currentIndex = currentIndex,
                correctCount = correctCount,
                totalAttempts = totalAttempts,
                resultsByIndex = resultsByIndex.toMap(),
                isFinished = isFinished
            )
        )
    }

    LaunchedEffect(items, mode) {
        combinedStages.clear()
        items.forEach { combinedStages[it.id] = 0 }
    }

    val rawProgress = when {
        items.isEmpty() -> 0f
        isFinished -> 1f
        mode == StudyMode.Combined -> combinedStages.values.count { it >= 2 }.toFloat() / items.size
        else -> currentIndex.toFloat() / queue.size.coerceAtLeast(1)
    }
    val animProgress by animateFloatAsState(
        targetValue = rawProgress.coerceIn(0f, 1f),
        animationSpec = tween(250),
        label = "arenaProgress"
    )

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        // Compact Arena Header + Mode Switcher
        MangCard(contentPadding = 12.dp, cornerRadius = 14.dp) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = title,
                    fontSize = 15.sp,
                    fontWeight = FontWeight.Bold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.weight(1f)
                )
                Spacer(Modifier.width(8.dp))
                if (items.isNotEmpty() && mode != StudyMode.Match) {
                    Surface(
                        shape = RoundedCornerShape(999.dp),
                        color = MaterialTheme.colorScheme.primaryContainer
                    ) {
                        val doneCount = if (mode == StudyMode.Combined) {
                            combinedStages.values.count { it >= 2 }
                        } else {
                            (currentIndex + if (isFinished) 0 else 1).coerceAtMost(queue.size)
                        }
                        Text(
                            text = "$doneCount / ${queue.size}",
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.Bold,
                            color = MaterialTheme.colorScheme.primary,
                            modifier = Modifier.padding(horizontal = 9.dp, vertical = 4.dp)
                        )
                    }
                }
            }

            if (items.isNotEmpty() && mode != StudyMode.Match) {
                LinearProgressIndicator(
                    progress = { animProgress },
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(5.dp)
                        .clip(RoundedCornerShape(999.dp)),
                    color = MaterialTheme.colorScheme.primary,
                    trackColor = MaterialTheme.colorScheme.surfaceVariant
                )
            }

            Row(
                modifier = Modifier.horizontalScroll(rememberScrollState()),
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                listOf(
                    Triple(StudyMode.Flashcard, "Flashcard", Icons.Rounded.Style),
                    Triple(StudyMode.MultipleChoice, "Trắc nghiệm", Icons.Rounded.Quiz),
                    Triple(StudyMode.Listening, "Nghe hiểu", Icons.Rounded.Headphones),
                    Triple(StudyMode.Written, "Điền từ", Icons.Rounded.Edit),
                    Triple(StudyMode.Combined, "Kết hợp", Icons.Rounded.Bolt),
                    Triple(StudyMode.Match, "Ghép thẻ", Icons.Rounded.Extension)
                ).forEach { (m, label, icon) ->
                    MangPillChip(
                        label = label,
                        selected = mode == m,
                        icon = icon,
                        onClick = { onSwitchMode(m) }
                    )
                }
            }

            // 1..N question number strip (green=correct, red=wrong, border=current)
            if (items.isNotEmpty() && mode != StudyMode.Match && mode != StudyMode.Combined) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    queue.forEachIndexed { idx, _ ->
                        val res = resultsByIndex[idx]
                        val isCurrent = idx == currentIndex && !isFinished
                        val bg = when (res) {
                            true -> MangColors.SuccessGreen.copy(alpha = 0.2f)
                            false -> MaterialTheme.colorScheme.errorContainer
                            null -> MaterialTheme.colorScheme.surfaceVariant
                        }
                        val fg = when (res) {
                            true -> MangColors.SuccessGreen
                            false -> MaterialTheme.colorScheme.error
                            null -> MaterialTheme.colorScheme.onSurfaceVariant
                        }
                        Surface(
                            modifier = Modifier
                                .size(30.dp)
                                .clip(RoundedCornerShape(8.dp))
                                .clickable {
                                    isFinished = false
                                    currentIndex = idx
                                },
                            shape = RoundedCornerShape(8.dp),
                            color = bg,
                            border = if (isCurrent) BorderStroke(1.5.dp, MaterialTheme.colorScheme.primary) else null
                        ) {
                            Box(contentAlignment = Alignment.Center) {
                                Text(
                                    text = "${idx + 1}",
                                    fontSize = 11.5.sp,
                                    fontWeight = if (isCurrent || res != null) FontWeight.Bold else FontWeight.Medium,
                                    color = if (isCurrent && res == null) MaterialTheme.colorScheme.primary else fg
                                )
                            }
                        }
                    }
                }
            }
        }

        if (items.isEmpty()) {
            MangCard(contentPadding = 24.dp) {
                Column(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalAlignment = Alignment.CenterHorizontally,
                    verticalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    Box(
                        modifier = Modifier
                            .size(52.dp)
                            .clip(RoundedCornerShape(14.dp))
                            .background(MaterialTheme.colorScheme.primaryContainer),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            Icons.AutoMirrored.Rounded.LibraryBooks,
                            contentDescription = null,
                            tint = MaterialTheme.colorScheme.primary,
                            modifier = Modifier.size(28.dp)
                        )
                    }
                    Text("Chưa có thẻ nào để học", fontWeight = FontWeight.Bold, fontSize = 16.sp)
                    Text(
                        "Hãy chọn một bộ từ ở Thư viện hoặc dùng Nhập AI để tạo thẻ mới.",
                        fontSize = 13.sp,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                        textAlign = TextAlign.Center
                    )
                    MangPrimaryButton(
                        text = "Về Thư viện",
                        icon = Icons.AutoMirrored.Rounded.LibraryBooks,
                        onClick = onBackToLibrary
                    )
                }
            }
            return@Column
        }

        if (isFinished) {
            val acc = if (totalAttempts > 0) (correctCount * 100 / totalAttempts) else 100
            MangCard(contentPadding = 24.dp) {
                Column(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalAlignment = Alignment.CenterHorizontally,
                    verticalArrangement = Arrangement.spacedBy(12.dp)
                ) {
                    Box(
                        modifier = Modifier
                            .size(56.dp)
                            .clip(RoundedCornerShape(16.dp))
                            .background(MangColors.SuccessGreen.copy(alpha = 0.16f)),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            Icons.Rounded.EmojiEvents,
                            contentDescription = null,
                            tint = MangColors.SuccessGreen,
                            modifier = Modifier.size(30.dp)
                        )
                    }
                    Text("Hoàn thành phiên học!", fontSize = 20.sp, fontWeight = FontWeight.Bold)
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(10.dp)
                    ) {
                        Surface(
                            modifier = Modifier.weight(1f),
                            shape = RoundedCornerShape(12.dp),
                            color = MaterialTheme.colorScheme.surfaceVariant
                        ) {
                            Column(
                                modifier = Modifier.padding(12.dp),
                                horizontalAlignment = Alignment.CenterHorizontally
                            ) {
                                Text("ĐỘ CHÍNH XÁC", fontSize = 10.sp, fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.onSurfaceVariant)
                                Text("$acc%", fontSize = 22.sp, fontWeight = FontWeight.Bold, color = MangColors.SuccessGreen)
                                Text("$correctCount/$totalAttempts lượt", fontSize = 11.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                            }
                        }
                        Surface(
                            modifier = Modifier.weight(1f),
                            shape = RoundedCornerShape(12.dp),
                            color = MaterialTheme.colorScheme.surfaceVariant
                        ) {
                            Column(
                                modifier = Modifier.padding(12.dp),
                                horizontalAlignment = Alignment.CenterHorizontally
                            ) {
                                Text("CẦN ÔN LẠI", fontSize = 10.sp, fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.onSurfaceVariant)
                                Text("${wrongItems.size}", fontSize = 22.sp, fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.primary)
                                Text("Từ chưa nhớ", fontSize = 11.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                            }
                        }
                    }
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        MangSecondaryButton(
                            text = "Học lại",
                            icon = Icons.Rounded.Refresh,
                            onClick = {
                                currentIndex = 0
                                correctCount = 0
                                totalAttempts = 0
                                wrongItems.clear()
                                resultsByIndex.clear()
                                items.forEach { combinedStages[it.id] = 0 }
                                isFinished = false
                            },
                            modifier = Modifier.weight(1f)
                        )
                        MangPrimaryButton(
                            text = "Về Thư viện",
                            icon = Icons.AutoMirrored.Rounded.LibraryBooks,
                            onClick = onBackToLibrary,
                            modifier = Modifier.weight(1f)
                        )
                    }
                }
            }
            return@Column
        }

        if (mode == StudyMode.Match) {
            MatchGameSection(items = items, deck = deck, onMatchBestTime = onMatchBestTime)
            return@Column
        }

        val currentItem = if (mode == StudyMode.Combined) {
            queue.firstOrNull { (combinedStages[it.id] ?: 0) < 2 }
        } else {
            queue.getOrNull(currentIndex)
        }

        if (currentItem == null) {
            isFinished = true
            return@Column
        }

        val activeMode = if (mode == StudyMode.Combined) {
            if ((combinedStages[currentItem.id] ?: 0) == 0) StudyMode.MultipleChoice else StudyMode.Written
        } else mode

        when (activeMode) {
            StudyMode.Flashcard -> {
                var flipped by remember(currentItem.id, currentIndex) { mutableStateOf(false) }
                val rotation by animateFloatAsState(
                    targetValue = if (flipped) 180f else 0f,
                    animationSpec = androidx.compose.animation.core.tween(durationMillis = 360),
                    label = "cardFlip3D"
                )
                val showBack = rotation > 90f

                MangCard(
                    contentPadding = 20.dp,
                    cornerRadius = 22.dp,
                    modifier = Modifier
                        .defaultMinSize(minHeight = 260.dp)
                        .graphicsLayer {
                            rotationY = rotation
                            cameraDistance = 14f * density
                        }
                        .clickable { flipped = !flipped }
                ) {
                  Column(
                      modifier = Modifier
                          .fillMaxWidth()
                          .graphicsLayer {
                              // Keep back face text readable (not horizontally mirrored)
                              rotationY = if (showBack) 180f else 0f
                          }
                  ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Surface(
                            shape = RoundedCornerShape(999.dp),
                            color = MaterialTheme.colorScheme.primaryContainer
                        ) {
                            Text(
                                text = when (currentItem.type.name) {
                                    "Grammar" -> "Ngữ pháp"
                                    "Note" -> "Ghi chú"
                                    else -> "Từ vựng"
                                },
                                fontSize = 11.sp,
                                color = MaterialTheme.colorScheme.primary,
                                fontWeight = FontWeight.Bold,
                                modifier = Modifier.padding(horizontal = 10.dp, vertical = 4.dp)
                            )
                        }
                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                            if (GeminiParserService.extractUniqueKanji(currentItem.term).isNotEmpty()) {
                                Surface(
                                    modifier = Modifier
                                        .clip(RoundedCornerShape(999.dp))
                                        .clickable { onAnalyzeKanji(currentItem.term) },
                                    shape = RoundedCornerShape(999.dp),
                                    color = MaterialTheme.colorScheme.primaryContainer
                                ) {
                                    Text(
                                        "漢",
                                        fontSize = 13.sp,
                                        fontWeight = FontWeight.Bold,
                                        color = MaterialTheme.colorScheme.primary,
                                        modifier = Modifier.padding(horizontal = 10.dp, vertical = 5.dp)
                                    )
                                }
                            }
                            Surface(
                                modifier = Modifier
                                    .clip(RoundedCornerShape(999.dp))
                                    .clickable { onSpeak(currentItem.reading.ifBlank { currentItem.term }) },
                                shape = RoundedCornerShape(999.dp),
                                color = MaterialTheme.colorScheme.surfaceVariant
                            ) {
                                Row(
                                    modifier = Modifier.padding(horizontal = 11.dp, vertical = 6.dp),
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    Icon(
                                        Icons.AutoMirrored.Rounded.VolumeUp,
                                        contentDescription = "Phát âm",
                                        tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                        modifier = Modifier.size(16.dp)
                                    )
                                    Spacer(Modifier.width(5.dp))
                                    Text("Phát âm", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                                }
                            }
                        }
                    }

                    Spacer(Modifier.height(16.dp))
                    Text(
                        text = currentItem.term,
                        fontSize = 36.sp,
                        lineHeight = 46.sp,
                        fontWeight = FontWeight.Bold,
                        textAlign = TextAlign.Center,
                        modifier = Modifier.fillMaxWidth()
                    )
                    if (currentItem.reading.isNotBlank() && currentItem.reading != currentItem.term) {
                        Spacer(Modifier.height(10.dp))
                        Text(
                            text = currentItem.reading,
                            fontSize = 18.sp,
                            lineHeight = 26.sp,
                            fontWeight = FontWeight.Medium,
                            color = MaterialTheme.colorScheme.primary,
                            textAlign = TextAlign.Center,
                            modifier = Modifier.fillMaxWidth()
                        )
                    }

                    if (showBack) {
                        Spacer(Modifier.height(12.dp))
                        HorizontalDivider(color = MaterialTheme.colorScheme.outline)
                        Spacer(Modifier.height(12.dp))
                        Text(
                            text = currentItem.meaning,
                            fontSize = 21.sp,
                            lineHeight = 29.sp,
                            fontWeight = FontWeight.Bold,
                            textAlign = TextAlign.Center,
                            modifier = Modifier.fillMaxWidth()
                        )
                        if (currentItem.exampleJp.isNotBlank()) {
                            Surface(
                                shape = RoundedCornerShape(10.dp),
                                color = MaterialTheme.colorScheme.surfaceVariant,
                                modifier = Modifier.fillMaxWidth()
                            ) {
                                Column(modifier = Modifier.padding(10.dp)) {
                                    Text(currentItem.exampleJp, fontSize = 13.5.sp, fontWeight = FontWeight.Medium)
                                    if (currentItem.exampleVi.isNotBlank()) {
                                        Text(currentItem.exampleVi, fontSize = 12.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                                    }
                                }
                            }
                        }
                        if (currentItem.note.isNotBlank()) {
                            Text(
                                text = currentItem.note,
                                fontSize = 12.sp,
                                color = MaterialTheme.colorScheme.primary,
                                textAlign = TextAlign.Center,
                                modifier = Modifier.fillMaxWidth()
                            )
                        }
                    } else {
                        Spacer(Modifier.height(18.dp))
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.Center,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Icon(
                                Icons.Rounded.TouchApp,
                                contentDescription = null,
                                tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                modifier = Modifier.size(15.dp)
                            )
                            Spacer(Modifier.width(5.dp))
                            Text(
                                "Chạm vào thẻ để lật mặt sau",
                                fontSize = 12.sp,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                    }
                  }
                }

                // 4 SRS Rating Buttons
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                    listOf(
                        Triple(ReviewRating.Again, "Quên", MaterialTheme.colorScheme.primary),
                        Triple(ReviewRating.Hard, "Khó", MangColors.WarningAmberLight),
                        Triple(ReviewRating.Good, "Nhớ", MangColors.SuccessGreen),
                        Triple(ReviewRating.Easy, "Dễ", MangColors.BlueInfoLight)
                    ).forEach { (rating, label, accent) ->
                        Surface(
                            modifier = Modifier
                                .weight(1f)
                                .clip(RoundedCornerShape(12.dp))
                                .clickable {
                                    totalAttempts++
                                    val isOk = rating != ReviewRating.Again
                                    resultsByIndex[currentIndex] = isOk
                                    if (!isOk) wrongItems.add(currentItem) else correctCount++
                                    onItemReviewed(currentItem, rating)
                                    if (currentIndex + 1 >= queue.size) isFinished = true else currentIndex++
                                },
                            shape = RoundedCornerShape(12.dp),
                            color = MaterialTheme.colorScheme.surface,
                            border = BorderStroke(1.dp, accent.copy(alpha = 0.45f))
                        ) {
                            Column(
                                modifier = Modifier.padding(vertical = 10.dp, horizontal = 4.dp),
                                horizontalAlignment = Alignment.CenterHorizontally
                            ) {
                                Text(label, fontSize = 12.5.sp, fontWeight = FontWeight.Bold, color = accent)
                                Spacer(Modifier.height(2.dp))
                                Text(
                                    SpacedRepetitionEngine.previewIntervalLabel(currentItem, rating),
                                    fontSize = 10.5.sp,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant
                                )
                            }
                        }
                    }
                }
            }

            StudyMode.MultipleChoice, StudyMode.Listening -> {
                val isListening = activeMode == StudyMode.Listening
                val question: MultipleChoiceQuestion = remember(currentItem.id, currentIndex, combinedStages[currentItem.id], isListening) {
                    QuizEngine.buildMultipleChoice(currentItem, items)
                }
                var chosenIndex by remember(question) { mutableStateOf<Int?>(null) }
                var showHint by remember(question) { mutableStateOf(false) }

                LaunchedEffect(question, isListening) {
                    if (isListening) {
                        onSpeak(currentItem.reading.ifBlank { currentItem.term })
                    }
                }

                // Auto-advance after 1s when correct
                LaunchedEffect(chosenIndex, question) {
                    if (chosenIndex == question.correctIndex && mode != StudyMode.Combined) {
                        delay(1000L)
                        if (currentIndex + 1 >= queue.size) isFinished = true else currentIndex++
                    }
                }

                MangCard(contentPadding = 18.dp) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text(
                            if (isListening) "NGHE HIỂU · CHỌN NGHĨA ĐÚNG" else "TRẮC NGHIỆM · CHỌN NGHĨA ĐÚNG",
                            fontSize = 10.5.sp,
                            fontWeight = FontWeight.Bold,
                            color = MaterialTheme.colorScheme.primary
                        )
                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                            if (!isListening && GeminiParserService.extractUniqueKanji(currentItem.term).isNotEmpty()) {
                                Surface(
                                    modifier = Modifier
                                        .clip(RoundedCornerShape(999.dp))
                                        .clickable { onAnalyzeKanji(currentItem.term) },
                                    shape = RoundedCornerShape(999.dp),
                                    color = MaterialTheme.colorScheme.primaryContainer
                                ) {
                                    Text(
                                        "漢",
                                        fontSize = 13.sp,
                                        fontWeight = FontWeight.Bold,
                                        color = MaterialTheme.colorScheme.primary,
                                        modifier = Modifier.padding(horizontal = 9.dp, vertical = 5.dp)
                                    )
                                }
                            }
                            Surface(
                                modifier = Modifier
                                    .size(34.dp)
                                    .clip(RoundedCornerShape(999.dp))
                                    .clickable { onSpeak(currentItem.reading.ifBlank { currentItem.term }) },
                                shape = RoundedCornerShape(999.dp),
                                color = MaterialTheme.colorScheme.surfaceVariant
                            ) {
                                Box(contentAlignment = Alignment.Center) {
                                    Icon(
                                        Icons.AutoMirrored.Rounded.VolumeUp,
                                        contentDescription = "Nghe",
                                        tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                        modifier = Modifier.size(18.dp)
                                    )
                                }
                            }
                        }
                    }

                    if (isListening && !showHint && chosenIndex == null) {
                        Spacer(Modifier.height(10.dp))
                        Surface(
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(14.dp))
                                .clickable { onSpeak(currentItem.reading.ifBlank { currentItem.term }) },
                            shape = RoundedCornerShape(14.dp),
                            color = MaterialTheme.colorScheme.surfaceVariant
                        ) {
                            Row(
                                modifier = Modifier.padding(vertical = 22.dp, horizontal = 16.dp),
                                horizontalArrangement = Arrangement.Center,
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Icon(Icons.Rounded.Headphones, contentDescription = null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(22.dp))
                                Spacer(Modifier.width(8.dp))
                                Text("Bấm để nghe phát âm", fontWeight = FontWeight.Bold, fontSize = 15.sp)
                            }
                        }
                        Spacer(Modifier.height(4.dp))
                        Text(
                            text = "Hiện chữ gợi ý",
                            fontSize = 12.sp,
                            fontWeight = FontWeight.SemiBold,
                            color = MaterialTheme.colorScheme.primary,
                            textAlign = TextAlign.Center,
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(8.dp))
                                .clickable { showHint = true }
                                .padding(vertical = 4.dp)
                        )
                    } else {
                        Spacer(Modifier.height(8.dp))
                        Text(
                            text = question.prompt,
                            fontSize = 30.sp,
                            lineHeight = 40.sp,
                            fontWeight = FontWeight.Bold,
                            textAlign = TextAlign.Center,
                            modifier = Modifier.fillMaxWidth()
                        )
                        if (question.subPrompt.isNotBlank()) {
                            Spacer(Modifier.height(8.dp))
                            Text(
                                text = question.subPrompt,
                                fontSize = 15.5.sp,
                                lineHeight = 22.sp,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                                textAlign = TextAlign.Center,
                                modifier = Modifier.fillMaxWidth()
                            )
                        }
                    }

                    Spacer(Modifier.height(4.dp))

                    question.options.forEachIndexed { idx, opt ->
                        val answered = chosenIndex != null
                        val isCorrectOpt = idx == question.correctIndex
                        val isChosenWrong = answered && idx == chosenIndex && !isCorrectOpt

                        val bg = when {
                            answered && isCorrectOpt -> MangColors.SuccessGreen.copy(alpha = 0.16f)
                            isChosenWrong -> MaterialTheme.colorScheme.errorContainer
                            else -> MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.5f)
                        }
                        val border = when {
                            answered && isCorrectOpt -> BorderStroke(1.5.dp, MangColors.SuccessGreen)
                            isChosenWrong -> BorderStroke(1.5.dp, MaterialTheme.colorScheme.error)
                            else -> BorderStroke(0.75.dp, MaterialTheme.colorScheme.outline)
                        }
                        val fg = when {
                            answered && isCorrectOpt -> MangColors.SuccessGreen
                            isChosenWrong -> MaterialTheme.colorScheme.onErrorContainer
                            else -> MaterialTheme.colorScheme.onSurface
                        }

                        Surface(
                            shape = RoundedCornerShape(12.dp),
                            color = bg,
                            border = border,
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(12.dp))
                                .clickable(enabled = !answered) {
                                    chosenIndex = idx
                                    totalAttempts++
                                    val ok = idx == question.correctIndex
                                    resultsByIndex[currentIndex] = ok
                                    if (ok) {
                                        correctCount++
                                        onItemReviewed(currentItem, ReviewRating.Good)
                                        if (mode == StudyMode.Combined) {
                                            combinedStages[currentItem.id] = 1
                                            queue.remove(currentItem)
                                            queue.add(currentItem)
                                        }
                                    } else {
                                        if (!wrongItems.contains(currentItem)) wrongItems.add(currentItem)
                                        onItemReviewed(currentItem, ReviewRating.Again)
                                        if (mode == StudyMode.Combined) {
                                            combinedStages[currentItem.id] = 0
                                            queue.remove(currentItem)
                                            queue.add(currentItem)
                                        }
                                    }
                                }
                        ) {
                            Row(
                                modifier = Modifier.padding(14.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Text(
                                    text = "${idx + 1}. $opt",
                                    fontSize = 14.sp,
                                    fontWeight = if (answered && isCorrectOpt) FontWeight.Bold else FontWeight.Medium,
                                    color = fg,
                                    modifier = Modifier.weight(1f)
                                )
                                if (answered && isCorrectOpt) {
                                    Icon(Icons.Rounded.CheckCircle, contentDescription = null, tint = MangColors.SuccessGreen, modifier = Modifier.size(18.dp))
                                } else if (isChosenWrong) {
                                    Icon(Icons.Rounded.ErrorOutline, contentDescription = null, tint = MaterialTheme.colorScheme.error, modifier = Modifier.size(18.dp))
                                }
                            }
                        }
                    }

                    if (chosenIndex != null) {
                        val ok = chosenIndex == question.correctIndex
                        Surface(
                            shape = RoundedCornerShape(10.dp),
                            color = if (ok) MangColors.SuccessGreen.copy(alpha = 0.16f) else MaterialTheme.colorScheme.errorContainer,
                            modifier = Modifier.fillMaxWidth()
                        ) {
                            Text(
                                text = if (ok) "Chính xác!" else "Đáp án đúng: ${question.options[question.correctIndex]}",
                                color = if (ok) MangColors.SuccessGreen else MaterialTheme.colorScheme.onErrorContainer,
                                fontWeight = FontWeight.Bold,
                                fontSize = 13.sp,
                                modifier = Modifier.padding(horizontal = 12.dp, vertical = 9.dp)
                            )
                        }
                        MangPrimaryButton(
                            text = "Tiếp theo",
                            icon = Icons.AutoMirrored.Rounded.ArrowForward,
                            onClick = {
                                if (mode != StudyMode.Combined) {
                                    if (currentIndex + 1 >= queue.size) isFinished = true else currentIndex++
                                }
                            },
                            modifier = Modifier.fillMaxWidth()
                        )
                    }
                }
            }

            StudyMode.Written -> {
                var userInput by remember(currentItem.id, currentIndex, combinedStages[currentItem.id]) { mutableStateOf("") }
                var checked by remember(currentItem.id, currentIndex, combinedStages[currentItem.id]) { mutableStateOf(false) }
                var isRight by remember(currentItem.id, currentIndex, combinedStages[currentItem.id]) { mutableStateOf(false) }

                // Auto-advance after 1s when written answer is correct
                LaunchedEffect(checked, isRight, currentItem.id) {
                    if (checked && isRight && mode != StudyMode.Combined) {
                        delay(1000L)
                        if (currentIndex + 1 >= queue.size) isFinished = true else currentIndex++
                    }
                }

                MangCard(contentPadding = 18.dp) {
                    Text(
                        "ĐIỀN TỪ TIẾNG NHẬT TƯƠNG ỨNG",
                        fontSize = 10.5.sp,
                        fontWeight = FontWeight.Bold,
                        color = MaterialTheme.colorScheme.primary
                    )
                    Text(currentItem.meaning, fontSize = 22.sp, fontWeight = FontWeight.Bold)
                    MangTextField(
                        value = userInput,
                        onValueChange = { if (!checked) userInput = it },
                        label = "Đáp án của bạn (Kanji hoặc Hiragana)",
                        placeholder = "Nhập từ tiếng Nhật..."
                    )
                    if (!checked) {
                        MangPrimaryButton(
                            text = "Kiểm tra đáp án",
                            onClick = {
                                checked = true
                                totalAttempts++
                                isRight = QuizEngine.checkWrittenAnswer(currentItem, userInput)
                                resultsByIndex[currentIndex] = isRight
                                if (isRight) {
                                    correctCount++
                                    onItemReviewed(currentItem, ReviewRating.Good)
                                    if (mode == StudyMode.Combined) combinedStages[currentItem.id] = 2
                                } else {
                                    if (!wrongItems.contains(currentItem)) wrongItems.add(currentItem)
                                    onItemReviewed(currentItem, ReviewRating.Again)
                                    if (mode == StudyMode.Combined) {
                                        combinedStages[currentItem.id] = 0
                                        queue.remove(currentItem)
                                        queue.add(currentItem)
                                    }
                                }
                            },
                            modifier = Modifier.fillMaxWidth()
                        )
                    } else {
                        val expected = if (currentItem.reading.isBlank() || currentItem.reading == currentItem.term) currentItem.term else "${currentItem.term} (${currentItem.reading})"
                        Surface(
                            shape = RoundedCornerShape(10.dp),
                            color = if (isRight) MangColors.SuccessGreen.copy(alpha = 0.16f) else MaterialTheme.colorScheme.errorContainer,
                            modifier = Modifier.fillMaxWidth()
                        ) {
                            Text(
                                text = if (isRight) "Chuẩn xác! $expected" else "Đáp án đúng: $expected",
                                color = if (isRight) MangColors.SuccessGreen else MaterialTheme.colorScheme.onErrorContainer,
                                fontWeight = FontWeight.Bold,
                                fontSize = 13.5.sp,
                                modifier = Modifier.padding(horizontal = 12.dp, vertical = 9.dp)
                            )
                        }
                        MangPrimaryButton(
                            text = "Tiếp theo",
                            icon = Icons.AutoMirrored.Rounded.ArrowForward,
                            onClick = {
                                if (mode != StudyMode.Combined) {
                                    if (currentIndex + 1 >= queue.size) isFinished = true else currentIndex++
                                }
                            },
                            modifier = Modifier.fillMaxWidth()
                        )
                    }
                }
            }

            else -> Unit
        }
    }
}

@Composable
private fun MatchGameSection(
    items: List<StudyItem>,
    deck: StudyDeck?,
    onMatchBestTime: (StudyDeck, Double) -> Unit
) {
    val pairs = remember(items) { items.shuffled().take(6) }
    val tiles = remember(pairs) {
        pairs.flatMap { p ->
            listOf(
                Triple(p.id, p.term, true),
                Triple(p.id, p.meaning, false)
            )
        }.shuffled()
    }
    val matchedIds = remember(pairs) { mutableStateListOf<String>() }
    var firstIdx by remember(pairs) { mutableStateOf<Int?>(null) }
    var elapsedSec by remember(pairs) { mutableDoubleStateOf(0.0) }
    var finished by remember(pairs) { mutableStateOf(false) }

    LaunchedEffect(pairs, finished) {
        while (!finished) {
            delay(100)
            elapsedSec += 0.1
        }
    }

    MangCard(contentPadding = 12.dp) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Icon(Icons.Rounded.Timer, contentDescription = null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(6.dp))
                Text(
                    text = "${"%.1f".format(elapsedSec)}s",
                    fontSize = 16.sp,
                    fontWeight = FontWeight.Bold,
                    color = MaterialTheme.colorScheme.primary
                )
            }
            Text(
                text = "Còn ${pairs.size - matchedIds.size} cặp",
                fontSize = 12.5.sp,
                fontWeight = FontWeight.SemiBold,
                color = MaterialTheme.colorScheme.onSurfaceVariant
            )
        }
    }

    tiles.chunked(2).forEachIndexed { rowIdx, row ->
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
            row.forEachIndexed { colIdx, (pairId, label, _) ->
                val idx = rowIdx * 2 + colIdx
                val isMatched = matchedIds.contains(pairId)
                val isSelected = firstIdx == idx
                Surface(
                    shape = RoundedCornerShape(14.dp),
                    color = when {
                        isMatched -> MangColors.SuccessGreen.copy(alpha = 0.16f)
                        isSelected -> MaterialTheme.colorScheme.primaryContainer
                        else -> MaterialTheme.colorScheme.surface
                    },
                    border = BorderStroke(
                        if (isSelected || isMatched) 1.5.dp else 0.75.dp,
                        when {
                            isMatched -> MangColors.SuccessGreen
                            isSelected -> MaterialTheme.colorScheme.primary
                            else -> MaterialTheme.colorScheme.outline
                        }
                    ),
                    modifier = Modifier
                        .weight(1f)
                        .height(78.dp)
                        .clip(RoundedCornerShape(14.dp))
                        .clickable(enabled = !isMatched) {
                            val prev = firstIdx
                            if (prev == null) {
                                firstIdx = idx
                            } else if (prev == idx) {
                                firstIdx = null
                            } else {
                                if (tiles[prev].first == pairId) {
                                    matchedIds.add(pairId)
                                    if (matchedIds.size >= pairs.size) {
                                        finished = true
                                        deck?.let { onMatchBestTime(it, elapsedSec) }
                                    }
                                }
                                firstIdx = null
                            }
                        }
                ) {
                    Box(
                        modifier = Modifier
                            .fillMaxSize()
                            .padding(10.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        if (isMatched) {
                            Icon(Icons.Rounded.CheckCircle, contentDescription = null, tint = MangColors.SuccessGreen, modifier = Modifier.size(22.dp))
                        } else {
                            Text(
                                text = label,
                                fontSize = 13.5.sp,
                                fontWeight = FontWeight.SemiBold,
                                textAlign = TextAlign.Center,
                                maxLines = 3,
                                overflow = TextOverflow.Ellipsis,
                                color = if (isSelected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurface
                            )
                        }
                    }
                }
            }
        }
    }
}
