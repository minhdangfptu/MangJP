package com.mangecosystem.mangjp.ui.screens

import android.content.Intent
import android.net.Uri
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
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.ArrowForwardIos
import androidx.compose.material.icons.automirrored.rounded.MenuBook
import androidx.compose.material.icons.automirrored.rounded.OpenInNew
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.CalendarToday
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material.icons.rounded.Link
import androidx.compose.material.icons.rounded.Save
import androidx.compose.material.icons.rounded.Schedule
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material3.DatePicker
import androidx.compose.material3.DatePickerDialog
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberDatePickerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.mangecosystem.mangjp.core.LessonNote
import com.mangecosystem.mangjp.core.VietnameseSearchHelper
import com.mangecosystem.mangjp.ui.components.ConfirmDialog
import com.mangecosystem.mangjp.ui.components.MangCard
import com.mangecosystem.mangjp.ui.components.MangPillChip
import com.mangecosystem.mangjp.ui.components.MangPrimaryButton
import com.mangecosystem.mangjp.ui.components.MangSecondaryButton
import com.mangecosystem.mangjp.ui.components.MangSectionHeader
import com.mangecosystem.mangjp.ui.components.MangTextField
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun LessonNotesScreen(
    notes: List<LessonNote>,
    selectedNoteId: String?,
    onSelectNote: (String?) -> Unit,
    onSaveNote: (LessonNote) -> Unit,
    onDeleteNote: (LessonNote) -> Unit,
    onSendToAi: (String) -> Unit
) {
    val context = LocalContext.current
    val dateFmt = remember { SimpleDateFormat("dd/MM/yyyy", Locale.getDefault()) }

    var isEditing by remember { mutableStateOf(false) }
    var searchQuery by remember { mutableStateOf("") }
    val filteredNotes = remember(notes, searchQuery) {
        notes.filter {
            VietnameseSearchHelper.matchesQuery(searchQuery, it.title, it.contentPlainText, it.homework, it.preparationMaterials)
        }.sortedByDescending { it.studyDateMillis }
    }

    val currentNote = remember(notes, selectedNoteId) {
        notes.firstOrNull { it.id == selectedNoteId } ?: notes.maxByOrNull { it.studyDateMillis }
    }

    var title by remember(currentNote?.id) { mutableStateOf(currentNote?.title.orEmpty()) }
    var studyDateMillis by remember(currentNote?.id) { mutableLongStateOf(currentNote?.studyDateMillis ?: System.currentTimeMillis()) }
    var studyTime by remember(currentNote?.id) { mutableStateOf(currentNote?.studyTime.orEmpty()) }
    var yt1 by remember(currentNote?.id) { mutableStateOf(currentNote?.youtubeLink1.orEmpty()) }
    var yt2 by remember(currentNote?.id) { mutableStateOf(currentNote?.youtubeLink2.orEmpty()) }
    var yt3 by remember(currentNote?.id) { mutableStateOf(currentNote?.youtubeLink3.orEmpty()) }
    var prep by remember(currentNote?.id) { mutableStateOf(currentNote?.preparationMaterials.orEmpty()) }
    var content by remember(currentNote?.id) { mutableStateOf(currentNote?.contentPlainText.orEmpty()) }
    var homework by remember(currentNote?.id) { mutableStateOf(currentNote?.homework.orEmpty()) }
    var nextPlan by remember(currentNote?.id) { mutableStateOf(currentNote?.nextSessionPlan.orEmpty()) }

    var showDatePicker by remember { mutableStateOf(false) }
    var showSaveConfirm by remember { mutableStateOf(false) }
    var showDeleteConfirm by remember { mutableStateOf(false) }

    // STEP 1: MASTER NOTES LIST SCREEN (choose a lesson note before editing!)
    if (!isEditing) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .verticalScroll(rememberScrollState())
                .padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    "Chọn buổi học để xem / sửa (${notes.size})",
                    fontSize = 13.5.sp,
                    fontWeight = FontWeight.SemiBold,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
                MangPrimaryButton(
                    text = "Bài mới",
                    icon = Icons.Rounded.Add,
                    onClick = {
                        val fresh = LessonNote(
                            studyDateMillis = System.currentTimeMillis(),
                            studyTime = "19:30 - 21:00",
                            title = "Bài học ${dateFmt.format(Date())}"
                        )
                        onSaveNote(fresh)
                        onSelectNote(fresh.id)
                        isEditing = true
                    }
                )
            }

            MangTextField(
                value = searchQuery,
                onValueChange = { searchQuery = it },
                placeholder = "Tìm bài học, BTVN, tài liệu...",
                leadingIcon = Icons.Rounded.Search
            )

            if (filteredNotes.isEmpty()) {
                Surface(
                    shape = RoundedCornerShape(20.dp),
                    color = MaterialTheme.colorScheme.surface,
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Text(
                        "Chưa có ghi chép nào. Bấm \"Bài mới\" để bắt đầu!",
                        modifier = Modifier.padding(20.dp),
                        fontSize = 13.5.sp,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                }
            } else {
                filteredNotes.forEach { note ->
                    Surface(
                        onClick = {
                            onSelectNote(note.id)
                            isEditing = true
                        },
                        shape = RoundedCornerShape(18.dp),
                        color = MaterialTheme.colorScheme.surface,
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        Row(
                            modifier = Modifier.padding(16.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Box(
                                modifier = Modifier
                                    .clip(RoundedCornerShape(12.dp))
                                    .background(MaterialTheme.colorScheme.primaryContainer)
                                    .padding(horizontal = 10.dp, vertical = 8.dp),
                                contentAlignment = Alignment.Center
                            ) {
                                Text(
                                    text = SimpleDateFormat("dd/MM", Locale.getDefault()).format(Date(note.studyDateMillis)),
                                    fontSize = 12.5.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = MaterialTheme.colorScheme.primary
                                )
                            }
                            Spacer(Modifier.width(12.dp))
                            Column(modifier = Modifier.weight(1f)) {
                                Text(
                                    text = note.title.ifBlank { "(Chưa đặt tên)" },
                                    fontWeight = FontWeight.Bold,
                                    fontSize = 15.sp,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                                val preview = note.contentPlainText.trim().lineSequence().firstOrNull()?.take(60)
                                    ?: note.studyTime.ifBlank { "Chưa có nội dung" }
                                Text(
                                    text = preview,
                                    fontSize = 12.5.sp,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                            Icon(
                                Icons.AutoMirrored.Rounded.ArrowForwardIos,
                                contentDescription = null,
                                tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                modifier = Modifier.size(15.dp)
                            )
                        }
                    }
                }
            }
        }
        return
    }

    // STEP 2: FOCUSED NOTE EDITOR SCREEN
    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        // Back to list pill
        Surface(
            onClick = { isEditing = false },
            shape = RoundedCornerShape(999.dp),
            color = MaterialTheme.colorScheme.surface
        ) {
            Row(
                modifier = Modifier.padding(horizontal = 12.dp, vertical = 8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Icon(Icons.AutoMirrored.Rounded.ArrowBack, contentDescription = "Danh sách", modifier = Modifier.size(16.dp))
                Spacer(Modifier.width(6.dp))
                Text("Danh sách ghi chép", fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
            }
        }

        // Main Editor Card
        MangCard {
            MangTextField(
                value = title,
                onValueChange = { title = it },
                label = "Tên bài học",
                placeholder = "VD: Minna Bài 15 - Ngữ pháp ています"
            )

            Row(
                horizontalArrangement = Arrangement.spacedBy(10.dp),
                verticalAlignment = Alignment.Bottom,
                modifier = Modifier.fillMaxWidth()
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = "NGÀY HỌC",
                        fontSize = 11.sp,
                        fontWeight = FontWeight.Bold,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                        modifier = Modifier.padding(bottom = 5.dp)
                    )
                    Surface(
                        modifier = Modifier
                            .fillMaxWidth()
                            .height(44.dp)
                            .clip(RoundedCornerShape(11.dp))
                            .clickable { showDatePicker = true },
                        shape = RoundedCornerShape(11.dp),
                        color = MaterialTheme.colorScheme.surfaceVariant,
                        border = BorderStroke(1.dp, MaterialTheme.colorScheme.outline)
                    ) {
                        Row(
                            modifier = Modifier.padding(horizontal = 12.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Icon(
                                Icons.Rounded.CalendarToday,
                                contentDescription = null,
                                tint = MaterialTheme.colorScheme.primary,
                                modifier = Modifier.size(16.dp)
                            )
                            Spacer(Modifier.width(8.dp))
                            Text(
                                dateFmt.format(Date(studyDateMillis)),
                                fontSize = 13.5.sp,
                                fontWeight = FontWeight.Medium
                            )
                        }
                    }
                }

                MangTextField(
                    value = studyTime,
                    onValueChange = { studyTime = it },
                    label = "Khung giờ",
                    placeholder = "19:30 - 21:00",
                    leadingIcon = Icons.Rounded.Schedule,
                    modifier = Modifier.weight(1f)
                )
            }

            // Support Links
            Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                Text(
                    text = "LINK HỖ TRỢ BÀI HỌC (YOUTUBE / DOCS)",
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
                listOf(
                    Triple(yt1, { v: String -> yt1 = v }, "Link hỗ trợ 1..."),
                    Triple(yt2, { v: String -> yt2 = v }, "Link hỗ trợ 2..."),
                    Triple(yt3, { v: String -> yt3 = v }, "Link hỗ trợ 3...")
                ).forEach { (linkVal, setter, hint) ->
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        MangTextField(
                            value = linkVal,
                            onValueChange = setter,
                            placeholder = hint,
                            leadingIcon = Icons.Rounded.Link,
                            modifier = Modifier.weight(1f)
                        )
                        Surface(
                            modifier = Modifier
                                .size(42.dp)
                                .clip(RoundedCornerShape(11.dp))
                                .clickable {
                                    if (linkVal.isNotBlank()) {
                                        val url = if (linkVal.startsWith("http")) linkVal else "https://$linkVal"
                                        runCatching { context.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url))) }
                                    }
                                },
                            shape = RoundedCornerShape(11.dp),
                            color = MaterialTheme.colorScheme.surfaceVariant,
                            border = BorderStroke(1.dp, MaterialTheme.colorScheme.outline)
                        ) {
                            Box(contentAlignment = Alignment.Center) {
                                Icon(
                                    Icons.AutoMirrored.Rounded.OpenInNew,
                                    contentDescription = "Mở link",
                                    tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                    modifier = Modifier.size(18.dp)
                                )
                            }
                        }
                    }
                }
            }

            // Formatting Quick Toolbar
            Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                Text(
                    text = "CHÈN NHANH ĐỊNH DẠNG",
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
                Row(
                    modifier = Modifier.horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    listOf(
                        "• Gạch đầu dòng" to "\n• ",
                        "◦ Cấp 2" to "\n  ◦ ",
                        "▪ Cấp 3" to "\n    ▪ ",
                        "【Tiêu đề】" to "\n【Tiêu đề】\n",
                        "Bảng 3 cột" to "\n| Cột 1 | Cột 2 | Cột 3 |\n|---|---|---|\n|  |  |  |\n"
                    ).forEach { (label, snippet) ->
                        MangPillChip(
                            label = label,
                            selected = false,
                            onClick = { content += snippet }
                        )
                    }
                }
            }

            MangTextField(
                value = content,
                onValueChange = { content = it },
                label = "Nội dung ghi chép bài học",
                placeholder = "Ghi chép ngữ pháp, từ vựng, ví dụ...",
                singleLine = false,
                minLines = 6,
                maxLines = 14
            )

            MangTextField(
                value = prep,
                onValueChange = { prep = it },
                label = "Tài liệu chuẩn bị",
                placeholder = "Sách, giáo trình, link tài liệu...",
                singleLine = false,
                minLines = 2
            )

            MangTextField(
                value = homework,
                onValueChange = { homework = it },
                label = "Bài tập về nhà",
                placeholder = "Bài tập cần hoàn thành...",
                singleLine = false,
                minLines = 2
            )

            MangTextField(
                value = nextPlan,
                onValueChange = { nextPlan = it },
                label = "Buổi sau / Ghi chú thêm",
                placeholder = "Nội dung buổi học tiếp theo...",
                singleLine = false,
                minLines = 2
            )

            // Action Buttons
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                MangSecondaryButton(
                    text = "Tách từ AI",
                    icon = Icons.Rounded.AutoAwesome,
                    onClick = { if (content.isNotBlank()) onSendToAi(content) },
                    modifier = Modifier.weight(1f)
                )
                MangPrimaryButton(
                    text = "Lưu bài",
                    icon = Icons.Rounded.Save,
                    onClick = { showSaveConfirm = true },
                    modifier = Modifier.weight(1f)
                )
                if (currentNote != null) {
                    Surface(
                        modifier = Modifier
                            .size(44.dp)
                            .clip(RoundedCornerShape(11.dp))
                            .clickable { showDeleteConfirm = true },
                        shape = RoundedCornerShape(11.dp),
                        color = MaterialTheme.colorScheme.primaryContainer,
                        border = BorderStroke(1.dp, MaterialTheme.colorScheme.primary.copy(alpha = 0.35f))
                    ) {
                        Box(contentAlignment = Alignment.Center) {
                            Icon(
                                Icons.Rounded.DeleteOutline,
                                contentDescription = "Xóa bài",
                                tint = MaterialTheme.colorScheme.primary,
                                modifier = Modifier.size(20.dp)
                            )
                        }
                    }
                }
            }
        }
    }

    if (showDatePicker) {
        val pickerState = rememberDatePickerState(initialSelectedDateMillis = studyDateMillis)
        DatePickerDialog(
            onDismissRequest = { showDatePicker = false },
            confirmButton = {
                TextButton(onClick = {
                    pickerState.selectedDateMillis?.let { studyDateMillis = it }
                    showDatePicker = false
                }) { Text("Chọn") }
            },
            dismissButton = {
                TextButton(onClick = { showDatePicker = false }) { Text("Hủy") }
            }
        ) {
            DatePicker(state = pickerState)
        }
    }

    if (showSaveConfirm) {
        val saveTitle = title.ifBlank { "Bài học ${dateFmt.format(Date())}" }
        ConfirmDialog(
            title = "Xác nhận lưu bài học",
            message = "Bạn có chắc muốn lưu ghi chép \"$saveTitle\"?",
            confirmText = "Lưu bài",
            onConfirm = {
                showSaveConfirm = false
                val trimmedContent = content.trim()
                val textChanged = currentNote != null && trimmedContent != currentNote.contentPlainText.trim()
                val updated = (currentNote ?: LessonNote()).copy(
                    title = saveTitle,
                    studyDateMillis = studyDateMillis,
                    studyTime = studyTime.trim(),
                    youtubeLink1 = yt1.trim(),
                    youtubeLink2 = yt2.trim(),
                    youtubeLink3 = yt3.trim(),
                    preparationMaterials = prep.trim(),
                    contentPlainText = trimmedContent,
                    contentXaml = if (textChanged) "" else (currentNote?.contentXaml ?: ""),
                    homework = homework.trim(),
                    nextSessionPlan = nextPlan.trim(),
                    updatedAtMillis = System.currentTimeMillis()
                )
                onSaveNote(updated)
            },
            onDismiss = { showSaveConfirm = false }
        )
    }

    if (showDeleteConfirm && currentNote != null) {
        ConfirmDialog(
            title = "Xác nhận xóa bài học",
            message = "Bạn có chắc muốn xóa bài học \"${currentNote.title}\"?",
            confirmText = "Xóa bài",
            onConfirm = {
                showDeleteConfirm = false
                onDeleteNote(currentNote)
            },
            onDismiss = { showDeleteConfirm = false }
        )
    }
}
