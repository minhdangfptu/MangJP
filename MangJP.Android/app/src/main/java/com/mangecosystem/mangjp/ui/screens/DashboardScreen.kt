package com.mangecosystem.mangjp.ui.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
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
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.VolumeUp
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.Bolt
import androidx.compose.material.icons.rounded.Draw
import androidx.compose.material.icons.rounded.LocalFireDepartment
import androidx.compose.material.icons.rounded.Psychology
import androidx.compose.material.icons.rounded.Timer
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.mangecosystem.mangjp.core.AppSettings
import com.mangecosystem.mangjp.core.GeminiParserService
import com.mangecosystem.mangjp.core.MangJpDatabase
import com.mangecosystem.mangjp.core.MasteryStatus
import com.mangecosystem.mangjp.core.SpacedRepetitionEngine
import com.mangecosystem.mangjp.core.StudyItem
import com.mangecosystem.mangjp.ui.theme.MangColors
import java.util.Calendar

@Composable
fun DashboardScreen(
    db: MangJpDatabase,
    settings: AppSettings,
    syncStatus: String,
    pomodoroTimeText: String,
    pomodoroRunning: Boolean,
    onStartSmartReview: () -> Unit,
    onStartWeakStudy: () -> Unit,
    onOpenSolver: () -> Unit,
    onOpenWriting: () -> Unit,
    onOpenPomodoro: () -> Unit,
    onSpeak: (String, String?) -> Unit,
    onAnalyzeKanji: (String) -> Unit
) {
    val summary = SpacedRepetitionEngine.getDueSummary(db.items)
    val todayReviews = if (db.reviewsTodayDateMillis != null && isSameDay(db.reviewsTodayDateMillis, System.currentTimeMillis())) {
        db.totalReviewsToday
    } else 0
    val weakItems = db.items
        .filter { it.wrongCount > 0 || it.status == MasteryStatus.Forgotten }
        .sortedWith(compareByDescending<StudyItem> { it.status == MasteryStatus.Forgotten }.thenByDescending { it.wrongCount })
        .take(5)

    val pGoal = settings.dailyPomodoroGoal.coerceAtLeast(1)
    val rGoal = settings.dailyReviewGoal.coerceAtLeast(1)
    val masteryPct = if (db.items.isNotEmpty()) (summary.masteredCount * 100 / db.items.size) else 0
    val userName = settings.currentFullName.ifBlank { settings.currentUsername.ifBlank { "bạn" } }

    LazyColumn(
        modifier = Modifier.fillMaxSize(),
        contentPadding = PaddingValues(start = 16.dp, end = 16.dp, top = 12.dp, bottom = 24.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        // 1. Clean Solid Quick-Action Hub (zero gradients, pastel rounded-squircle tiles)
        item {
            Surface(
                shape = RoundedCornerShape(22.dp),
                color = MaterialTheme.colorScheme.surface,
                modifier = Modifier.fillMaxWidth()
            ) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 8.dp, vertical = 14.dp),
                    horizontalArrangement = Arrangement.SpaceEvenly
                ) {
                    AmisQuickTile("Ôn tập", Icons.Rounded.Bolt, MaterialTheme.colorScheme.primary, onStartSmartReview, Modifier.weight(1f))
                    AmisQuickTile("Luyện viết", Icons.Rounded.Draw, MangColors.BlueInfoLight, onOpenWriting, Modifier.weight(1f))
                    AmisQuickTile("Giải bài AI", Icons.Rounded.Psychology, Color(0xFF9333EA), onOpenSolver, Modifier.weight(1f))
                    AmisQuickTile(
                        if (pomodoroRunning) pomodoroTimeText else "Pomodoro",
                        Icons.Rounded.Timer,
                        MangColors.SuccessGreen,
                        onOpenPomodoro,
                        Modifier.weight(1f)
                    )
                }
            }
        }

        // 2. MISA AMIS AVA-style AI Assistant Summary Card (clean solid palette, zero gradients)
        item {
            Surface(
                shape = RoundedCornerShape(22.dp),
                color = MaterialTheme.colorScheme.surface,
                modifier = Modifier.fillMaxWidth()
            ) {
                Column(
                    modifier = Modifier.padding(16.dp),
                    verticalArrangement = Arrangement.spacedBy(12.dp)
                ) {
                    // Header row
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Box(
                                modifier = Modifier
                                    .size(34.dp)
                                    .clip(RoundedCornerShape(10.dp))
                                    .background(MaterialTheme.colorScheme.primary),
                                contentAlignment = Alignment.Center
                            ) {
                                Icon(
                                    Icons.Rounded.AutoAwesome,
                                    contentDescription = null,
                                    tint = Color.White,
                                    modifier = Modifier.size(18.dp)
                                )
                            }
                            Spacer(Modifier.width(10.dp))
                            Column {
                                Text(
                                    text = "Trợ lý MăngJP AI",
                                    fontSize = 14.5.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = MaterialTheme.colorScheme.onSurface
                                )
                                Text(
                                    text = "Tóm tắt học tập hôm nay",
                                    fontSize = 11.5.sp,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant
                                )
                            }
                        }
                        Surface(
                            shape = RoundedCornerShape(999.dp),
                            color = MangColors.WarningAmberLight.copy(alpha = 0.14f)
                        ) {
                            Row(
                                modifier = Modifier.padding(horizontal = 9.dp, vertical = 4.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Icon(
                                    Icons.Rounded.LocalFireDepartment,
                                    contentDescription = null,
                                    tint = MangColors.WarningAmberLight,
                                    modifier = Modifier.size(13.dp)
                                )
                                Spacer(Modifier.width(3.dp))
                                Text(
                                    "${db.dailyStreak} ngày",
                                    fontSize = 11.5.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = MangColors.WarningAmberLight,
                                    style = TextStyle(fontFeatureSettings = "tnum")
                                )
                            }
                        }
                    }

                    // Clean inner summary box (solid soft tint, zero gradient)
                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(16.dp))
                            .border(width = 1.dp, color = MaterialTheme.colorScheme.outline.copy(alpha = 0.45f), shape = RoundedCornerShape(16.dp))
                            .background(MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.45f))
                            .padding(14.dp),
                        verticalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Text(
                            text = "Chào $userName! Đây là tiến độ của bạn hôm nay:",
                            fontSize = 13.5.sp,
                            fontWeight = FontWeight.Medium,
                            color = MaterialTheme.colorScheme.onSurface
                        )
                        Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                            SummaryBullet("${summary.totalDueCount} từ", "đến hạn cần ôn ngay")
                            SummaryBullet("${weakItems.size} từ yếu", "nên ưu tiên xem lại")
                            SummaryBullet("$masteryPct% đã thuộc", "trên tổng ${db.items.size} thẻ")
                        }
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.End
                        ) {
                            Text(
                                text = if (summary.totalDueCount > 0) "Ôn tập ngay →" else "Xem bộ thẻ →",
                                fontSize = 13.5.sp,
                                fontWeight = FontWeight.Bold,
                                color = MaterialTheme.colorScheme.primary,
                                modifier = Modifier
                                    .clip(RoundedCornerShape(8.dp))
                                    .clickable(onClick = onStartSmartReview)
                                    .padding(horizontal = 6.dp, vertical = 2.dp)
                            )
                        }
                    }
                }
            }
        }

        // 3. Clean 4-column status tiles
        item {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                AmisStatusTile("Mới", summary.newCount, MaterialTheme.colorScheme.onSurfaceVariant, Modifier.weight(1f))
                AmisStatusTile("Đang học", summary.learningCount, MangColors.BlueInfoLight, Modifier.weight(1.1f))
                AmisStatusTile("Cần ôn", summary.totalDueCount, MaterialTheme.colorScheme.primary, Modifier.weight(1f))
                AmisStatusTile("Thuộc", summary.masteredCount, MangColors.SuccessGreen, Modifier.weight(1f))
            }
        }

        // 4. Daily Goals Card
        item {
            Surface(
                shape = RoundedCornerShape(20.dp),
                color = MaterialTheme.colorScheme.surface,
                modifier = Modifier.fillMaxWidth()
            ) {
                Column(
                    modifier = Modifier.padding(16.dp),
                    verticalArrangement = Arrangement.spacedBy(12.dp)
                ) {
                    Text(
                        "Mục tiêu ngày",
                        fontSize = 14.5.sp,
                        fontWeight = FontWeight.Bold,
                        color = MaterialTheme.colorScheme.onSurface
                    )
                    AmisGoalBar("Lượt ôn tập", todayReviews, rGoal, MaterialTheme.colorScheme.primary)
                    AmisGoalBar("Phiên Pomodoro", settings.pomodoroSessionsToday, pGoal, MangColors.SuccessGreen)
                }
            }
        }

        // 5. Priority Weak Words inside ONE clean container
        if (weakItems.isNotEmpty()) {
            item {
                Surface(
                    shape = RoundedCornerShape(22.dp),
                    color = MaterialTheme.colorScheme.surface,
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Column(modifier = Modifier.padding(vertical = 14.dp)) {
                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(horizontal = 16.dp, vertical = 2.dp),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text(
                                text = "Từ cần ưu tiên",
                                fontSize = 14.5.sp,
                                fontWeight = FontWeight.Bold,
                                color = MaterialTheme.colorScheme.onSurface
                            )
                            Text(
                                text = "Ôn ngay →",
                                fontSize = 12.5.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = MaterialTheme.colorScheme.primary,
                                modifier = Modifier
                                    .clip(RoundedCornerShape(8.dp))
                                    .clickable(onClick = onStartWeakStudy)
                                    .padding(horizontal = 6.dp, vertical = 2.dp)
                            )
                        }
                        Spacer(Modifier.height(6.dp))

                        weakItems.forEachIndexed { idx, item ->
                            Row(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .padding(start = 16.dp, end = 6.dp, top = 8.dp, bottom = 8.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                val firstChar = item.term.firstOrNull()?.toString() ?: "漢"
                                Box(
                                    modifier = Modifier
                                        .size(42.dp)
                                        .clip(RoundedCornerShape(13.dp))
                                        .background(MaterialTheme.colorScheme.primaryContainer),
                                    contentAlignment = Alignment.Center
                                ) {
                                    Text(
                                        text = firstChar,
                                        fontSize = 19.sp,
                                        fontWeight = FontWeight.Bold,
                                        color = MaterialTheme.colorScheme.primary
                                    )
                                }
                                Spacer(Modifier.width(12.dp))
                                Column(modifier = Modifier.weight(1f)) {
                                    Text(
                                        text = if (item.reading.isBlank() || item.reading == item.term) item.term else "${item.term} · ${item.reading}",
                                        fontWeight = FontWeight.Bold,
                                        fontSize = 14.5.sp,
                                        color = MaterialTheme.colorScheme.onSurface,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                    Text(
                                        text = item.meaning,
                                        fontSize = 12.5.sp,
                                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                }
                                if (GeminiParserService.extractUniqueKanji(item.term).isNotEmpty()) {
                                    IconButton(onClick = { onAnalyzeKanji(item.term) }, modifier = Modifier.size(36.dp)) {
                                        Text("漢", fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.primary, fontSize = 15.sp)
                                    }
                                }
                                IconButton(onClick = { onSpeak(item.term, item.reading) }, modifier = Modifier.size(36.dp)) {
                                    Icon(
                                        Icons.AutoMirrored.Rounded.VolumeUp,
                                        contentDescription = "Nghe",
                                        tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                        modifier = Modifier.size(19.dp)
                                    )
                                }
                            }
                            if (idx < weakItems.lastIndex) {
                                HorizontalDivider(
                                    modifier = Modifier.padding(start = 70.dp, end = 16.dp),
                                    thickness = 0.75.dp,
                                    color = MaterialTheme.colorScheme.outline.copy(alpha = 0.35f)
                                )
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun AmisQuickTile(
    label: String,
    icon: ImageVector,
    tint: Color,
    onClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    Column(
        modifier = modifier
            .clip(RoundedCornerShape(16.dp))
            .clickable(onClick = onClick)
            .padding(vertical = 4.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(7.dp)
    ) {
        Box(
            modifier = Modifier
                .size(50.dp)
                .clip(RoundedCornerShape(16.dp))
                .background(tint.copy(alpha = 0.14f)),
            contentAlignment = Alignment.Center
        ) {
            Icon(icon, contentDescription = label, tint = tint, modifier = Modifier.size(24.dp))
        }
        Text(
            text = label,
            fontSize = 11.5.sp,
            fontWeight = FontWeight.SemiBold,
            color = MaterialTheme.colorScheme.onSurface,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis
        )
    }
}

@Composable
private fun SummaryBullet(highlight: String, rest: String) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Text("•  ", fontSize = 13.5.sp, fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.primary)
        Text(highlight, fontSize = 13.5.sp, fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.onSurface)
        Text(" $rest", fontSize = 13.5.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
}

@Composable
private fun AmisStatusTile(
    label: String,
    count: Int,
    accent: Color,
    modifier: Modifier = Modifier
) {
    Surface(
        shape = RoundedCornerShape(16.dp),
        color = MaterialTheme.colorScheme.surface,
        modifier = modifier
    ) {
        Column(
            modifier = Modifier.padding(horizontal = 8.dp, vertical = 10.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(2.dp)
        ) {
            Text(
                text = count.toString(),
                fontSize = 17.sp,
                fontWeight = FontWeight.ExtraBold,
                color = accent,
                style = TextStyle(fontFeatureSettings = "tnum")
            )
            Text(
                text = label,
                fontSize = 11.sp,
                fontWeight = FontWeight.Medium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis
            )
        }
    }
}

@Composable
private fun AmisGoalBar(label: String, done: Int, goal: Int, color: Color) {
    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
            Text(label, fontSize = 13.sp, fontWeight = FontWeight.Medium, color = MaterialTheme.colorScheme.onSurfaceVariant)
            Text(
                "$done / $goal",
                fontSize = 13.sp,
                fontWeight = FontWeight.Bold,
                color = color,
                style = TextStyle(fontFeatureSettings = "tnum")
            )
        }
        LinearProgressIndicator(
            progress = { (done.toFloat() / goal.coerceAtLeast(1).toFloat()).coerceIn(0f, 1f) },
            modifier = Modifier
                .fillMaxWidth()
                .height(8.dp)
                .clip(RoundedCornerShape(999.dp)),
            color = color,
            trackColor = color.copy(alpha = 0.14f),
            gapSize = 0.dp,
            drawStopIndicator = {}
        )
    }
}

private fun isSameDay(a: Long, b: Long): Boolean {
    val c1 = Calendar.getInstance().apply { timeInMillis = a }
    val c2 = Calendar.getInstance().apply { timeInMillis = b }
    return c1.get(Calendar.YEAR) == c2.get(Calendar.YEAR) && c1.get(Calendar.DAY_OF_YEAR) == c2.get(Calendar.DAY_OF_YEAR)
}
