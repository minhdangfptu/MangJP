package com.mangecosystem.mangjp.ui.screens

import android.graphics.Bitmap
import android.graphics.Canvas as AndroidCanvas
import android.graphics.Paint
import android.graphics.Path as AndroidPath
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.Undo
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.VolumeUp
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.mangecosystem.mangjp.core.GeminiParserService
import com.mangecosystem.mangjp.core.StudyDeck
import com.mangecosystem.mangjp.core.StudyItem
import kotlin.math.max
import kotlin.math.roundToInt

private data class DrawStroke(val points: List<Offset>)

@Composable
fun WritingPracticeScreen(
    decks: List<StudyDeck>,
    allItems: List<StudyItem>,
    onSpeak: (String, String?) -> Unit,
    onAnalyzeKanji: (String) -> Unit
) {
    var selectedDeckId by remember { mutableStateOf<String?>(null) }
    var customInput by remember { mutableStateOf("") }
    var activeIndex by remember { mutableIntStateOf(0) }
    var showGuide by remember { mutableStateOf(true) }
    var canvasSize by remember { mutableStateOf(IntSize(300, 300)) }
    val strokes = remember { mutableStateListOf<DrawStroke>() }
    var activePoints by remember { mutableStateOf<List<Offset>>(emptyList()) }
    var lastScore by remember { mutableStateOf<Int?>(null) }
    val bestScores = remember { mutableStateMapOf<String, Int>() }

    val defaultKana = remember {
        "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわをん"
            .map { it.toString() }
    }

    val charList = remember(selectedDeckId, customInput, allItems) {
        when {
            customInput.isNotBlank() -> customInput.filterNot { it.isWhitespace() }.map { it.toString() }.distinct()
            selectedDeckId != null -> {
                allItems.filter { it.deckId == selectedDeckId }
                    .flatMap { item -> item.term.filter { it in '\u3040'..'\u9FFF' }.map { it.toString() } }
                    .distinct()
                    .ifEmpty { defaultKana }
            }
            else -> defaultKana
        }
    }

    val currentChar = charList.getOrElse(activeIndex.coerceIn(0, (charList.size - 1).coerceAtLeast(0))) { "あ" }
    val strokeColor = MaterialTheme.colorScheme.onSurface
    val gridColor = MaterialTheme.colorScheme.outlineVariant

    LazyColumn(
        modifier = Modifier.fillMaxSize(),
        contentPadding = PaddingValues(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        item {
            Text("✍ Luyện viết Kana & Kanji", style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold)
        }

        // Deck chips
        item {
            Row(
                modifier = Modifier.horizontalScroll(rememberScrollState()),
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                FilterChip(
                    selected = selectedDeckId == null && customInput.isBlank(),
                    onClick = {
                        selectedDeckId = null
                        customInput = ""
                        activeIndex = 0
                        strokes.clear()
                        lastScore = null
                    },
                    label = { Text("Hiragana") }
                )
                decks.forEach { d ->
                    FilterChip(
                        selected = selectedDeckId == d.id && customInput.isBlank(),
                        onClick = {
                            selectedDeckId = d.id
                            customInput = ""
                            activeIndex = 0
                            strokes.clear()
                            lastScore = null
                        },
                        label = { Text(d.title, maxLines = 1) }
                    )
                }
            }
        }

        // Custom chars input
        item {
            OutlinedTextField(
                value = customInput,
                onValueChange = {
                    customInput = it
                    activeIndex = 0
                    strokes.clear()
                    lastScore = null
                },
                label = { Text("Hoặc nhập chữ bất kỳ (VD: 駐車)") },
                singleLine = true,
                modifier = Modifier.fillMaxWidth()
            )
        }

        // Character selector strip
        item {
            Row(
                modifier = Modifier.horizontalScroll(rememberScrollState()),
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                charList.forEachIndexed { idx, ch ->
                    val score = bestScores[ch]
                    val isCurrent = idx == activeIndex
                    val bg = when {
                        score != null && score >= 70 -> Color(0xFF10B981).copy(alpha = 0.2f)
                        score != null -> Color(0xFFEF4444).copy(alpha = 0.2f)
                        else -> MaterialTheme.colorScheme.surfaceVariant
                    }
                    val border = if (isCurrent) MaterialTheme.colorScheme.primary else Color.Transparent
                    Surface(
                        onClick = {
                            activeIndex = idx
                            strokes.clear()
                            lastScore = null
                        },
                        shape = RoundedCornerShape(10.dp),
                        color = bg,
                        border = BorderStroke(if (isCurrent) 2.dp else 0.dp, border),
                        modifier = Modifier.size(44.dp)
                    ) {
                        Box(contentAlignment = Alignment.Center) {
                            Text(ch, fontSize = 20.sp, fontWeight = FontWeight.Bold)
                        }
                    }
                }
            }
        }

        // Active Character Header + Actions
        item {
            Card(shape = RoundedCornerShape(16.dp), colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surface)) {
                Column(modifier = Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                            Surface(
                                shape = RoundedCornerShape(10.dp),
                                color = MaterialTheme.colorScheme.primaryContainer,
                                modifier = Modifier.size(46.dp)
                            ) {
                                Box(contentAlignment = Alignment.Center) {
                                    Text(currentChar, fontSize = 26.sp, fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.onPrimaryContainer)
                                }
                            }
                            Column {
                                Text("Chữ đang luyện", style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.Bold)
                                Text(
                                    bestScores[currentChar]?.let { "Điểm cao nhất: $it%" } ?: "Viết theo mẫu rồi bấm Chấm điểm",
                                    style = MaterialTheme.typography.bodySmall,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant
                                )
                            }
                        }
                        Row {
                            if (GeminiParserService.extractUniqueKanji(currentChar).isNotEmpty()) {
                                IconButton(onClick = { onAnalyzeKanji(currentChar) }) {
                                    Icon(Icons.Rounded.Search, contentDescription = "Phân tích Kanji", tint = MaterialTheme.colorScheme.primary)
                                }
                            }
                            IconButton(onClick = { onSpeak(currentChar, null) }) {
                                Icon(Icons.Rounded.VolumeUp, contentDescription = "Phát âm", tint = MaterialTheme.colorScheme.primary)
                            }
                        }
                    }

                    // Touch Drawing Pad
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .aspectRatio(1f)
                            .clip(RoundedCornerShape(16.dp))
                            .background(MaterialTheme.colorScheme.surfaceVariant)
                            .border(1.5.dp, MaterialTheme.colorScheme.primary.copy(alpha = 0.5f), RoundedCornerShape(16.dp))
                            .onSizeChanged { canvasSize = it }
                            .pointerInput(currentChar) {
                                detectDragGestures(
                                    onDragStart = { start -> activePoints = listOf(start) },
                                    onDrag = { change, _ ->
                                        change.consume()
                                        activePoints = activePoints + change.position
                                    },
                                    onDragEnd = {
                                        if (activePoints.size > 1) strokes.add(DrawStroke(activePoints))
                                        activePoints = emptyList()
                                    }
                                )
                            },
                        contentAlignment = Alignment.Center
                    ) {
                        if (showGuide) {
                            Text(
                                currentChar,
                                fontSize = 200.sp,
                                color = MaterialTheme.colorScheme.onSurface.copy(alpha = 0.14f),
                                textAlign = TextAlign.Center
                            )
                        }
                        Canvas(modifier = Modifier.fillMaxSize()) {
                            val dash = PathEffect.dashPathEffect(floatArrayOf(12f, 12f), 0f)
                            drawLine(gridColor, Offset(size.width / 2, 0f), Offset(size.width / 2, size.height), strokeWidth = 2f, pathEffect = dash)
                            drawLine(gridColor, Offset(0f, size.height / 2), Offset(size.width, size.height / 2), strokeWidth = 2f, pathEffect = dash)

                            val strokeStyle = Stroke(width = 18f, cap = StrokeCap.Round, join = StrokeJoin.Round)
                            strokes.forEach { s ->
                                val path = Path()
                                s.points.forEachIndexed { i, p ->
                                    if (i == 0) path.moveTo(p.x, p.y) else path.lineTo(p.x, p.y)
                                }
                                drawPath(path, strokeColor, style = strokeStyle)
                            }
                            if (activePoints.size > 1) {
                                val path = Path()
                                activePoints.forEachIndexed { i, p ->
                                    if (i == 0) path.moveTo(p.x, p.y) else path.lineTo(p.x, p.y)
                                }
                                drawPath(path, strokeColor, style = strokeStyle)
                            }
                        }
                    }

                    lastScore?.let { sc ->
                        val good = sc >= 70
                        Surface(
                            shape = RoundedCornerShape(10.dp),
                            color = (if (good) Color(0xFF10B981) else Color(0xFFEF4444)).copy(alpha = 0.16f),
                            modifier = Modifier.fillMaxWidth()
                        ) {
                            Text(
                                text = if (good) "✓ Đạt chuẩn! Điểm khớp: $sc%" else "✕ Cần luyện thêm ($sc%). Hãy viết đúng nét và không tô kín ô.",
                                modifier = Modifier.padding(12.dp),
                                fontWeight = FontWeight.Bold,
                                color = if (good) Color(0xFF10B981) else Color(0xFFEF4444),
                                textAlign = TextAlign.Center
                            )
                        }
                    }

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text("Hiện chữ mờ", style = MaterialTheme.typography.bodySmall)
                            Spacer(Modifier.width(6.dp))
                            Switch(checked = showGuide, onCheckedChange = { showGuide = it })
                        }
                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                            FilledTonalButton(onClick = { if (strokes.isNotEmpty()) strokes.removeAt(strokes.lastIndex) }) {
                                Icon(Icons.AutoMirrored.Rounded.Undo, contentDescription = "Hoàn tác", modifier = Modifier.size(18.dp))
                            }
                            FilledTonalButton(onClick = {
                                strokes.clear()
                                lastScore = null
                            }) {
                                Icon(Icons.Rounded.DeleteOutline, contentDescription = "Xóa", modifier = Modifier.size(18.dp))
                            }
                            Button(onClick = {
                                val score = gradeStrokes(currentChar, strokes.toList(), canvasSize)
                                lastScore = score
                                val prev = bestScores[currentChar] ?: 0
                                if (score > prev) bestScores[currentChar] = score
                            }) {
                                Icon(Icons.Rounded.Check, contentDescription = null, modifier = Modifier.size(18.dp))
                                Spacer(Modifier.width(4.dp))
                                Text("Chấm")
                            }
                        }
                    }
                }
            }
        }
    }
}

private fun gradeStrokes(target: String, strokes: List<DrawStroke>, srcSize: IntSize): Int {
    if (strokes.isEmpty() || srcSize.width <= 0 || srcSize.height <= 0) return 0
    val size = 96
    val refBmp = Bitmap.createBitmap(size, size, Bitmap.Config.ARGB_8888)
    val refCanvas = AndroidCanvas(refBmp)
    val refPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = android.graphics.Color.WHITE
        textSize = 68f
        textAlign = Paint.Align.CENTER
    }
    val fm = refPaint.fontMetrics
    val baseline = size / 2f - (fm.ascent + fm.descent) / 2f
    refCanvas.drawText(target, size / 2f, baseline, refPaint)

    val userBmp = Bitmap.createBitmap(size, size, Bitmap.Config.ARGB_8888)
    val userCanvas = AndroidCanvas(userBmp)
    val sx = size.toFloat() / srcSize.width.toFloat()
    val sy = size.toFloat() / srcSize.height.toFloat()
    val userPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = android.graphics.Color.WHITE
        style = Paint.Style.STROKE
        strokeWidth = 7f
        strokeCap = Paint.Cap.ROUND
        strokeJoin = Paint.Join.ROUND
    }
    strokes.forEach { s ->
        val p = AndroidPath()
        s.points.forEachIndexed { idx, pt ->
            if (idx == 0) p.moveTo(pt.x * sx, pt.y * sy) else p.lineTo(pt.x * sx, pt.y * sy)
        }
        userCanvas.drawPath(p, userPaint)
    }

    var refTotal = 0
    var refCovered = 0
    var userTotal = 0
    var userInBounds = 0
    val pad = 6
    val refMask = Array(size) { y -> BooleanArray(size) { x -> android.graphics.Color.alpha(refBmp.getPixel(x, y)) > 60 } }
    val userMask = Array(size) { y -> BooleanArray(size) { x -> android.graphics.Color.alpha(userBmp.getPixel(x, y)) > 60 } }

    fun near(mask: Array<BooleanArray>, cx: Int, cy: Int, r: Int): Boolean {
        for (dy in -r..r) for (dx in -r..r) {
            val nx = cx + dx
            val ny = cy + dy
            if (nx in 0 until size && ny in 0 until size && mask[ny][nx]) return true
        }
        return false
    }

    var area = 0
    for (y in pad until size - pad) {
        for (x in pad until size - pad) {
            area++
            if (refMask[y][x]) {
                refTotal++
                if (near(userMask, x, y, 2)) refCovered++
            }
            if (userMask[y][x]) {
                userTotal++
                if (near(refMask, x, y, 3)) userInBounds++
            }
        }
    }
    if (refTotal == 0 || userTotal == 0 || area == 0) return 0

    val recall = refCovered.toDouble() / refTotal
    val precision = userInBounds.toDouble() / userTotal
    var score = if (recall + precision > 0) (2 * recall * precision) / (recall + precision) else 0.0
    val inkRatio = userTotal.toDouble() / refTotal
    val fillFraction = userTotal.toDouble() / area
    if (fillFraction > 0.45 || inkRatio > 3.5) score *= 0.12
    else if (inkRatio > 2.2) score *= max(0.25, 1.0 - (inkRatio - 2.2) * 0.55)
    else if (inkRatio < 0.25) score *= max(0.2, inkRatio / 0.25)

    return (score * 100).roundToInt().coerceIn(1, 99)
}
