package com.mangecosystem.mangjp.ui.screens

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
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
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowLeft
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowRight
import androidx.compose.material.icons.automirrored.rounded.MenuBook
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.CalendarMonth
import androidx.compose.material.icons.rounded.CloudDone
import androidx.compose.material.icons.rounded.CloudUpload
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material.icons.rounded.Edit
import androidx.compose.material.icons.rounded.NotificationsNone
import androidx.compose.material.icons.rounded.Schedule
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.mangecosystem.mangjp.core.LessonNote
import com.mangecosystem.mangjp.ui.MangJpUiState
import com.mangecosystem.mangjp.ui.components.ConfirmDialog
import com.mangecosystem.mangjp.ui.components.MangCard
import com.mangecosystem.mangjp.ui.components.MangPillChip
import com.mangecosystem.mangjp.ui.components.MangPrimaryButton
import com.mangecosystem.mangjp.ui.components.MangSecondaryButton
import com.mangecosystem.mangjp.ui.components.MangSectionHeader
import com.mangecosystem.mangjp.ui.components.MangTextField
import java.time.Instant
import java.time.LocalDate
import java.time.YearMonth
import java.time.ZoneId
import java.time.format.DateTimeFormatter

@Composable
fun CalendarScreen(
    uiState: MangJpUiState,
    onOpenNote: (LessonNote) -> Unit,
    onSaveNote: (LessonNote) -> Unit,
    onDeleteNote: (LessonNote) -> Unit,
    onPushToGoogle: (LessonNote) -> Unit,
    modifier: Modifier = Modifier
) {
    val zone = remember { ZoneId.systemDefault() }
    val today = remember { LocalDate.now(zone) }
    var currentMonth by remember { mutableStateOf(YearMonth.from(today)) }
    var selectedDate by remember { mutableStateOf(today) }

    var editingNote by remember { mutableStateOf<LessonNote?>(null) }
    var quickTitle by remember { mutableStateOf("") }
    var quickTime by remember { mutableStateOf("19:30 - 21:00") }
    var quickPrep by remember { mutableStateOf("") }
    var notePendingDelete by remember { mutableStateOf<LessonNote?>(null) }

    val notesByDate = remember(uiState.db.lessonNotes) {
        uiState.db.lessonNotes.groupBy { note ->
            Instant.ofEpochMilli(note.studyDateMillis).atZone(zone).toLocalDate()
        }
    }

    val selectedDayNotes = remember(notesByDate, selectedDate) {
        notesByDate[selectedDate].orEmpty().sortedBy { it.studyTime }
    }

    val dateFormatter = remember { DateTimeFormatter.ofPattern("dd/MM/yyyy") }

    if (notePendingDelete != null) {
        val target = notePendingDelete!!
        ConfirmDialog(
            title = "Xóa buổi học",
            message = "Bạn có chắc muốn xóa buổi học \"${target.title.ifBlank { "Không tiêu đề" }}\" khỏi lịch?",
            confirmText = "Xóa buổi học",
            onConfirm = {
                onDeleteNote(target)
                if (editingNote?.id == target.id) {
                    editingNote = null
                    quickTitle = ""
                    quickPrep = ""
                }
                notePendingDelete = null
            },
            onDismiss = { notePendingDelete = null }
        )
    }

    LazyColumn(
        modifier = modifier.fillMaxSize(),
        contentPadding = PaddingValues(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        // Calendar Month Grid
        item {
            MangCard {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.SpaceBetween
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Box(
                            modifier = Modifier
                                .size(32.dp)
                                .clip(RoundedCornerShape(9.dp))
                                .background(MaterialTheme.colorScheme.primaryContainer),
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                Icons.Rounded.CalendarMonth,
                                contentDescription = null,
                                tint = MaterialTheme.colorScheme.primary,
                                modifier = Modifier.size(18.dp)
                            )
                        }
                        Spacer(Modifier.width(10.dp))
                        Text(
                            text = "Tháng ${currentMonth.monthValue} / ${currentMonth.year}",
                            fontSize = 16.sp,
                            fontWeight = FontWeight.Bold
                        )
                    }
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        TextButton(onClick = {
                            currentMonth = YearMonth.from(today)
                            selectedDate = today
                        }) {
                            Text("Hôm nay", fontSize = 12.sp, fontWeight = FontWeight.Bold)
                        }
                        IconButton(onClick = { currentMonth = currentMonth.minusMonths(1) }, modifier = Modifier.size(32.dp)) {
                            Icon(Icons.AutoMirrored.Rounded.KeyboardArrowLeft, contentDescription = "Tháng trước")
                        }
                        IconButton(onClick = { currentMonth = currentMonth.plusMonths(1) }, modifier = Modifier.size(32.dp)) {
                            Icon(Icons.AutoMirrored.Rounded.KeyboardArrowRight, contentDescription = "Tháng sau")
                        }
                    }
                }

                Row(modifier = Modifier.fillMaxWidth()) {
                    listOf("T2", "T3", "T4", "T5", "T6", "T7", "CN").forEach { day ->
                        Text(
                            text = day,
                            modifier = Modifier.weight(1f),
                            textAlign = TextAlign.Center,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                    }
                }

                val firstOfMonth = currentMonth.atDay(1)
                val leadingEmpty = (firstOfMonth.dayOfWeek.value - 1)
                val daysInMonth = currentMonth.lengthOfMonth()
                val totalCells = ((leadingEmpty + daysInMonth + 6) / 7) * 7

                Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    for (row in 0 until (totalCells / 7)) {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(4.dp)
                        ) {
                            for (col in 0 until 7) {
                                val cellIndex = row * 7 + col
                                val dayNumber = cellIndex - leadingEmpty + 1
                                if (dayNumber in 1..daysInMonth) {
                                    val cellDate = currentMonth.atDay(dayNumber)
                                    val isSelected = cellDate == selectedDate
                                    val isToday = cellDate == today
                                    val dayNotes = notesByDate[cellDate].orEmpty()
                                    val bgColor = when {
                                        isSelected -> MaterialTheme.colorScheme.primary
                                        isToday -> MaterialTheme.colorScheme.primaryContainer
                                        else -> MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.5f)
                                    }
                                    val fgColor = when {
                                        isSelected -> MaterialTheme.colorScheme.onPrimary
                                        isToday -> MaterialTheme.colorScheme.primary
                                        else -> MaterialTheme.colorScheme.onSurface
                                    }
                                    Box(
                                        modifier = Modifier
                                            .weight(1f)
                                            .aspectRatio(1f)
                                            .clip(RoundedCornerShape(10.dp))
                                            .background(bgColor)
                                            .clickable { selectedDate = cellDate },
                                        contentAlignment = Alignment.Center
                                    ) {
                                        Column(horizontalAlignment = Alignment.CenterHorizontally) {
                                            Text(
                                                text = dayNumber.toString(),
                                                fontSize = 13.sp,
                                                fontWeight = if (isSelected || isToday) FontWeight.Bold else FontWeight.Medium,
                                                color = fgColor
                                            )
                                            if (dayNotes.isNotEmpty()) {
                                                Spacer(Modifier.height(2.dp))
                                                Box(
                                                    modifier = Modifier
                                                        .size(5.dp)
                                                        .clip(CircleShape)
                                                        .background(
                                                            if (isSelected) MaterialTheme.colorScheme.onPrimary
                                                            else MaterialTheme.colorScheme.primary
                                                        )
                                                )
                                            }
                                        }
                                    }
                                } else {
                                    Spacer(modifier = Modifier.weight(1f).aspectRatio(1f))
                                }
                            }
                        }
                    }
                }
            }
        }

        // Selected Day Agenda
        item {
            MangCard {
                MangSectionHeader(
                    title = "Ngày ${selectedDate.format(dateFormatter)}",
                    subtitle = "${selectedDayNotes.size} buổi học trong ngày",
                    icon = Icons.Rounded.Schedule
                )

                if (selectedDayNotes.isEmpty()) {
                    Text(
                        text = "Chưa có buổi học nào vào ngày này. Thêm nhanh ở khung bên dưới.",
                        fontSize = 13.sp,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                } else {
                    selectedDayNotes.forEach { note ->
                        Surface(
                            shape = RoundedCornerShape(12.dp),
                            color = MaterialTheme.colorScheme.surfaceVariant,
                            border = BorderStroke(0.75.dp, MaterialTheme.colorScheme.outline)
                        ) {
                            Column(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .padding(12.dp),
                                verticalArrangement = Arrangement.spacedBy(8.dp)
                            ) {
                                Text(
                                    text = note.title.ifBlank { "Buổi học ${selectedDate.format(dateFormatter)}" },
                                    fontWeight = FontWeight.Bold,
                                    fontSize = 14.5.sp,
                                    maxLines = 2,
                                    overflow = TextOverflow.Ellipsis
                                )
                                Row(
                                    verticalAlignment = Alignment.CenterVertically,
                                    horizontalArrangement = Arrangement.spacedBy(10.dp)
                                ) {
                                    Row(verticalAlignment = Alignment.CenterVertically) {
                                        Icon(
                                            Icons.Rounded.Schedule,
                                            contentDescription = null,
                                            modifier = Modifier.size(14.dp),
                                            tint = MaterialTheme.colorScheme.onSurfaceVariant
                                        )
                                        Spacer(Modifier.width(4.dp))
                                        Text(
                                            note.studyTime.ifBlank { "Chưa đặt giờ" },
                                            fontSize = 12.sp,
                                            color = MaterialTheme.colorScheme.onSurfaceVariant
                                        )
                                    }
                                    Row(verticalAlignment = Alignment.CenterVertically) {
                                        Icon(
                                            Icons.Rounded.NotificationsNone,
                                            contentDescription = null,
                                            modifier = Modifier.size(14.dp),
                                            tint = MaterialTheme.colorScheme.onSurfaceVariant
                                        )
                                        Spacer(Modifier.width(4.dp))
                                        Text(
                                            "Nhắc trước ${uiState.settings.studyTimeReminderLeadMinutes}p",
                                            fontSize = 12.sp,
                                            color = MaterialTheme.colorScheme.onSurfaceVariant
                                        )
                                    }
                                }
                                if (note.preparationMaterials.isNotBlank()) {
                                    Text(
                                        text = "Chuẩn bị: ${note.preparationMaterials}",
                                        fontSize = 12.sp,
                                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                                        maxLines = 2,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                }
                                Row(
                                    modifier = Modifier.fillMaxWidth(),
                                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    MangPillChip(
                                        label = "Mở ghi chép",
                                        selected = false,
                                        icon = Icons.AutoMirrored.Rounded.MenuBook,
                                        onClick = { onOpenNote(note) }
                                    )
                                    MangPillChip(
                                        label = if (note.googleEventId.isNotBlank()) "Đã đẩy Google" else "Đẩy Google",
                                        selected = note.googleEventId.isNotBlank(),
                                        icon = if (note.googleEventId.isNotBlank()) Icons.Rounded.CloudDone else Icons.Rounded.CloudUpload,
                                        onClick = { onPushToGoogle(note) }
                                    )
                                    MangPillChip(
                                        label = "Sửa",
                                        selected = false,
                                        icon = Icons.Rounded.Edit,
                                        onClick = {
                                            editingNote = note
                                            quickTitle = note.title
                                            quickTime = note.studyTime.ifBlank { "19:30 - 21:00" }
                                            quickPrep = note.preparationMaterials
                                        }
                                    )
                                    Spacer(Modifier.weight(1f))
                                    Surface(
                                        modifier = Modifier
                                            .size(32.dp)
                                            .clip(RoundedCornerShape(999.dp))
                                            .clickable { notePendingDelete = note },
                                        shape = RoundedCornerShape(999.dp),
                                        color = MaterialTheme.colorScheme.primaryContainer
                                    ) {
                                        Box(contentAlignment = Alignment.Center) {
                                            Icon(
                                                Icons.Rounded.DeleteOutline,
                                                contentDescription = "Xóa buổi học",
                                                tint = MaterialTheme.colorScheme.primary,
                                                modifier = Modifier.size(16.dp)
                                            )
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        // Quick Add / Edit Session Card
        item {
            MangCard {
                MangSectionHeader(
                    title = if (editingNote != null) "Cập nhật buổi học" else "Thêm buổi học ${selectedDate.format(dateFormatter)}",
                    icon = if (editingNote != null) Icons.Rounded.Edit else Icons.Rounded.Add
                )

                MangTextField(
                    value = quickTitle,
                    onValueChange = { quickTitle = it },
                    label = "Tên buổi học",
                    placeholder = "VD: Minna Bài 15 - Ngữ pháp ています"
                )

                MangTextField(
                    value = quickTime,
                    onValueChange = { quickTime = it },
                    label = "Khung giờ học",
                    placeholder = "VD: 19:30 - 21:00",
                    leadingIcon = Icons.Rounded.Schedule
                )

                MangTextField(
                    value = quickPrep,
                    onValueChange = { quickPrep = it },
                    label = "Tài liệu chuẩn bị (tuỳ chọn)",
                    placeholder = "VD: Sách Minna, vở ghi..."
                )

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    if (editingNote != null) {
                        MangSecondaryButton(
                            text = "Hủy sửa",
                            onClick = {
                                editingNote = null
                                quickTitle = ""
                                quickTime = "19:30 - 21:00"
                                quickPrep = ""
                            },
                            modifier = Modifier.weight(1f)
                        )
                    }
                    MangPrimaryButton(
                        text = if (editingNote != null) "Lưu thay đổi" else "Thêm vào lịch",
                        icon = Icons.Rounded.Add,
                        onClick = {
                            val targetMillis = selectedDate.atTime(9, 0).atZone(zone).toInstant().toEpochMilli()
                            val existing = editingNote
                            val saved = if (existing != null) {
                                existing.copy(
                                    title = quickTitle.ifBlank { existing.title },
                                    studyTime = quickTime,
                                    preparationMaterials = quickPrep,
                                    updatedAtMillis = System.currentTimeMillis()
                                )
                            } else {
                                LessonNote(
                                    studyDateMillis = targetMillis,
                                    studyTime = quickTime,
                                    title = quickTitle.ifBlank { "Buổi học ${selectedDate.format(dateFormatter)}" },
                                    preparationMaterials = quickPrep
                                )
                            }
                            onSaveNote(saved)
                            editingNote = null
                            quickTitle = ""
                            quickPrep = ""
                        },
                        modifier = Modifier.weight(1f)
                    )
                }
            }
        }
    }
}
