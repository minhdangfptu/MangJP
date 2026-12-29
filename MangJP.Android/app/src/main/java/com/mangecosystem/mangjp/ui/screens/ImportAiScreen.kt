package com.mangecosystem.mangjp.ui.screens

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Image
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
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.Bolt
import androidx.compose.material.icons.rounded.CameraAlt
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material.icons.rounded.Image
import androidx.compose.material.icons.rounded.Layers
import androidx.compose.material.icons.rounded.Save
import androidx.compose.material.icons.rounded.Translate
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.positionInParent
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.mangecosystem.mangjp.core.AppSettings
import com.mangecosystem.mangjp.core.GeminiParserService
import com.mangecosystem.mangjp.core.ImageAttachment
import com.mangecosystem.mangjp.core.JapaneseKanaConverter
import com.mangecosystem.mangjp.core.StudyItem
import com.mangecosystem.mangjp.core.StudyItemType
import com.mangecosystem.mangjp.ui.components.MangCard
import com.mangecosystem.mangjp.ui.components.MangPillChip
import com.mangecosystem.mangjp.ui.components.MangPrimaryButton
import com.mangecosystem.mangjp.ui.components.MangSecondaryButton
import com.mangecosystem.mangjp.ui.components.MangSectionHeader
import com.mangecosystem.mangjp.ui.components.MangTextField
import com.mangecosystem.mangjp.ui.theme.MangColors
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.ByteArrayOutputStream
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import kotlin.math.max
import kotlin.math.roundToInt

@Composable
fun ImportAiScreen(
    settings: AppSettings,
    prefillText: String,
    onSaveDeck: (String, List<StudyItem>) -> Unit,
    onShowToast: (String, Boolean) -> Unit
) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val scrollState = rememberScrollState()
    val today = remember { SimpleDateFormat("dd/MM/yyyy", Locale.getDefault()).format(Date()) }

    var inputText by remember { mutableStateOf("") }
    var deckTitle by remember { mutableStateOf("Bài học $today") }
    val selectedImages = remember { mutableStateListOf<ImageAttachment>() }
    var isBusy by remember { mutableStateOf(false) }
    var statusText by remember { mutableStateOf("") }
    val parsedItems = remember { mutableStateListOf<StudyItem>() }
    var resultsSectionY by remember { mutableIntStateOf(0) }

    LaunchedEffect(prefillText) {
        if (prefillText.isNotBlank()) inputText = prefillText
    }

    val pickImagesLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.PickMultipleVisualMedia(maxItems = 8)
    ) { uris: List<Uri> ->
        if (uris.isNotEmpty()) {
            scope.launch {
                val compressedList = withContext(Dispatchers.IO) {
                    uris.mapNotNull { uri ->
                        compressImageForAi(context, uri)?.let { bytes ->
                            ImageAttachment(bytes = bytes, mimeType = "image/jpeg")
                        }
                    }
                }
                if (compressedList.isNotEmpty()) {
                    val remaining = (8 - selectedImages.size).coerceAtLeast(0)
                    val toAdd = compressedList.take(remaining)
                    selectedImages.addAll(toAdd)
                    val totalKb = selectedImages.sumOf { it.bytes.size } / 1024
                    onShowToast("Đã đính kèm ${selectedImages.size} ảnh (${totalKb} KB) cho AI!", true)
                } else {
                    onShowToast("Không đọc được ảnh đã chọn. Hãy thử ảnh khác.", false)
                }
            }
        }
    }

    val takePhotoLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.TakePicturePreview()
    ) { bmp: Bitmap? ->
        if (bmp != null) {
            scope.launch {
                val bytes = withContext(Dispatchers.IO) {
                    val out = ByteArrayOutputStream()
                    bmp.compress(Bitmap.CompressFormat.JPEG, 86, out)
                    out.toByteArray()
                }
                if (selectedImages.size < 8) {
                    selectedImages.add(ImageAttachment(bytes = bytes, mimeType = "image/jpeg"))
                    onShowToast("Đã chụp và đính kèm ảnh #${selectedImages.size} cho AI!", true)
                } else {
                    onShowToast("Đã đạt tối đa 8 ảnh đính kèm.", false)
                }
            }
        }
    }

    fun launchImagePicker() {
        pickImagesLauncher.launch(
            PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)
        )
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(scrollState)
            .padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        // 1. Input & Image Attachment Card
        MangCard {
            MangSectionHeader(
                title = "Nhập bài học bằng AI",
                subtitle = "Dán văn bản hoặc chọn ảnh chụp từ điện thoại",
                icon = Icons.Rounded.AutoAwesome
            )

            MangTextField(
                value = inputText,
                onValueChange = { inputText = it },
                label = "Văn bản / Ghi chú / Hội thoại",
                placeholder = "VD: 覚える - おぼえる - ghi nhớ\n〜てしまう - lỡ làm gì...",
                singleLine = false,
                minLines = 3,
                maxLines = 8
            )

            // Multi-Image Preview Strip
            if (selectedImages.isNotEmpty()) {
                val totalKb = (selectedImages.sumOf { it.bytes.size } / 1024).coerceAtLeast(1)
                Surface(
                    shape = RoundedCornerShape(12.dp),
                    color = MaterialTheme.colorScheme.surfaceVariant,
                    border = BorderStroke(1.dp, MaterialTheme.colorScheme.outline),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Column(
                        modifier = Modifier.padding(10.dp),
                        verticalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text(
                                text = "${selectedImages.size} ảnh đính kèm · $totalKb KB",
                                fontSize = 12.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                                if (selectedImages.size < 8) {
                                    Text(
                                        text = "📷 Chụp thêm",
                                        fontSize = 12.sp,
                                        fontWeight = FontWeight.Bold,
                                        color = MaterialTheme.colorScheme.primary,
                                        modifier = Modifier.clickable { takePhotoLauncher.launch(null) }
                                    )
                                    Text(
                                        text = "+ Chọn ảnh",
                                        fontSize = 12.sp,
                                        fontWeight = FontWeight.Bold,
                                        color = MaterialTheme.colorScheme.primary,
                                        modifier = Modifier.clickable { launchImagePicker() }
                                    )
                                }
                                Text(
                                    text = "Xóa hết",
                                    fontSize = 12.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                                    modifier = Modifier.clickable { selectedImages.clear() }
                                )
                            }
                        }

                        LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            itemsIndexed(selectedImages) { imgIdx, img ->
                                val bmp = remember(img.bytes) {
                                    runCatching {
                                        BitmapFactory.decodeByteArray(img.bytes, 0, img.bytes.size)?.asImageBitmap()
                                    }.getOrNull()
                                }
                                Box(
                                    modifier = Modifier
                                        .size(92.dp)
                                        .clip(RoundedCornerShape(10.dp))
                                        .background(MaterialTheme.colorScheme.surface)
                                ) {
                                    if (bmp != null) {
                                        Image(
                                            bitmap = bmp,
                                            contentDescription = "Ảnh ${imgIdx + 1}",
                                            contentScale = ContentScale.Crop,
                                            modifier = Modifier.fillMaxSize()
                                        )
                                    }
                                    Surface(
                                        modifier = Modifier
                                            .align(Alignment.TopEnd)
                                            .padding(4.dp)
                                            .size(22.dp)
                                            .clip(RoundedCornerShape(999.dp))
                                            .clickable { selectedImages.removeAt(imgIdx) },
                                        shape = RoundedCornerShape(999.dp),
                                        color = MaterialTheme.colorScheme.surface.copy(alpha = 0.92f)
                                    ) {
                                        Box(contentAlignment = Alignment.Center) {
                                            Icon(Icons.Rounded.Close, contentDescription = "Bỏ ảnh", modifier = Modifier.size(13.dp))
                                        }
                                    }
                                    Surface(
                                        modifier = Modifier
                                            .align(Alignment.BottomStart)
                                            .padding(4.dp),
                                        shape = RoundedCornerShape(6.dp),
                                        color = MaterialTheme.colorScheme.surface.copy(alpha = 0.85f)
                                    ) {
                                        Text(
                                            text = "#${imgIdx + 1}",
                                            fontSize = 10.sp,
                                            fontWeight = FontWeight.Bold,
                                            modifier = Modifier.padding(horizontal = 5.dp, vertical = 1.dp)
                                        )
                                    }
                                }
                            }
                        }
                    }
                }
            } else {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    MangSecondaryButton(
                        text = "Chụp ảnh",
                        icon = Icons.Rounded.CameraAlt,
                        onClick = { takePhotoLauncher.launch(null) },
                        modifier = Modifier.weight(1f)
                    )
                    MangSecondaryButton(
                        text = "Chọn ảnh",
                        icon = Icons.Rounded.Image,
                        onClick = { launchImagePicker() },
                        modifier = Modifier.weight(1f)
                    )
                }
            }

            if (isBusy) {
                LinearProgressIndicator(
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(4.dp)
                        .clip(RoundedCornerShape(999.dp)),
                    color = MaterialTheme.colorScheme.primary
                )
            }

            Row(
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                modifier = Modifier.fillMaxWidth()
            ) {
                MangPrimaryButton(
                    text = if (isBusy) "Đang phân tích..." else "Phân tích AI",
                    icon = Icons.Rounded.AutoAwesome,
                    enabled = !isBusy,
                    onClick = {
                        scope.launch {
                            isBusy = true
                            statusText = ""
                            val res = GeminiParserService.parseWithGemini(
                                settings.geminiApiKey,
                                settings.geminiModel,
                                inputText,
                                selectedImages.toList()
                            )
                            isBusy = false
                            if (res.success) {
                                parsedItems.clear()
                                parsedItems.addAll(res.items)
                                if (res.deckTitle.isNotBlank()) deckTitle = res.deckTitle
                                statusText = "Đã tách được ${res.items.size} mục từ vựng / ngữ pháp!"
                                if (resultsSectionY > 0) {
                                    scrollState.animateScrollTo(resultsSectionY)
                                }
                            } else {
                                onShowToast(res.errorMessage ?: "Không phân tích được.", false)
                            }
                        }
                    },
                    modifier = Modifier.weight(1f)
                )

                MangSecondaryButton(
                    text = "Tách Offline",
                    icon = Icons.Rounded.Bolt,
                    enabled = !isBusy,
                    onClick = {
                        scope.launch {
                            val res = GeminiParserService.parseOfflineText(inputText)
                            if (res.success) {
                                parsedItems.clear()
                                parsedItems.addAll(res.items)
                                deckTitle = res.deckTitle
                                statusText = "Đã tách nhanh ${res.items.size} mục!"
                                if (resultsSectionY > 0) {
                                    scrollState.animateScrollTo(resultsSectionY)
                                }
                            } else {
                                onShowToast(res.errorMessage ?: "Không tách được.", false)
                            }
                        }
                    },
                    modifier = Modifier.weight(1f)
                )
            }
        }

        // 2. Quick Kana / Kanji Tools Strip
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .horizontalScroll(rememberScrollState()),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            MangPillChip(
                label = "Thêm thẻ tay",
                selected = false,
                icon = Icons.Rounded.Add,
                onClick = { parsedItems.add(StudyItem()) }
            )
            MangPillChip(
                label = "あ → Hiragana",
                selected = false,
                icon = Icons.Rounded.Translate,
                onClick = {
                    if (parsedItems.isEmpty() && inputText.isNotBlank()) {
                        inputText = JapaneseKanaConverter.toHiragana(inputText)
                    } else {
                        for (i in parsedItems.indices) {
                            val it = parsedItems[i]
                            parsedItems[i] = it.copy(
                                term = JapaneseKanaConverter.toHiragana(it.term),
                                reading = JapaneseKanaConverter.toHiragana(it.reading.ifBlank { it.term })
                            )
                        }
                    }
                    onShowToast("Đã chuyển sang Hiragana.", true)
                }
            )
            MangPillChip(
                label = "ア → Katakana",
                selected = false,
                onClick = {
                    if (parsedItems.isEmpty() && inputText.isNotBlank()) {
                        inputText = JapaneseKanaConverter.toKatakana(inputText)
                    } else {
                        for (i in parsedItems.indices) {
                            val it = parsedItems[i]
                            parsedItems[i] = it.copy(term = JapaneseKanaConverter.toKatakana(it.term))
                        }
                    }
                    onShowToast("Đã chuyển sang Katakana.", true)
                }
            )
            MangPillChip(
                label = "漢 → Kanji (AI)",
                selected = false,
                onClick = {
                    if (parsedItems.isEmpty()) {
                        onShowToast("Hãy thêm hoặc tách thẻ trước khi chuyển Kanji.", false)
                    } else {
                        scope.launch {
                            isBusy = true
                            val res = GeminiParserService.convertToKanji(
                                settings.geminiApiKey,
                                settings.geminiModel,
                                parsedItems.toList()
                            )
                            isBusy = false
                            if (res.success) {
                                for (i in 0 until minOf(parsedItems.size, res.items.size)) {
                                    val cur = parsedItems[i]
                                    val conv = res.items[i]
                                    parsedItems[i] = cur.copy(
                                        term = conv.term.ifBlank { cur.term },
                                        reading = conv.reading.ifBlank { cur.reading },
                                        meaning = cur.meaning.ifBlank { conv.meaning }
                                    )
                                }
                                onShowToast("Đã chuyển sang Kanji!", true)
                            } else {
                                onShowToast(res.errorMessage ?: "Lỗi chuyển Kanji.", false)
                            }
                        }
                    }
                }
            )
        }

        // 3. Clearly Separated Results Section
        if (parsedItems.isNotEmpty()) {
            Spacer(Modifier.height(4.dp))
            HorizontalDivider(
                thickness = 1.dp,
                color = MaterialTheme.colorScheme.outline,
                modifier = Modifier.onGloballyPositioned { coords ->
                    resultsSectionY = coords.positionInParent().y.roundToInt()
                }
            )

            // Results Summary & Save Header Card
            MangCard(
                borderColor = MaterialTheme.colorScheme.primary.copy(alpha = 0.5f),
                contentPadding = 14.dp
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Box(
                            modifier = Modifier
                                .size(32.dp)
                                .clip(RoundedCornerShape(9.dp))
                                .background(MangColors.SuccessBgLight),
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                Icons.Rounded.CheckCircle,
                                contentDescription = null,
                                tint = MangColors.SuccessGreen,
                                modifier = Modifier.size(18.dp)
                            )
                        }
                        Spacer(Modifier.width(10.dp))
                        Column {
                            Text(
                                text = "Kết quả phân tích (${parsedItems.size} thẻ)",
                                fontSize = 15.5.sp,
                                fontWeight = FontWeight.Bold
                            )
                            Text(
                                text = statusText.ifBlank { "Kiểm tra, chỉnh sửa rồi lưu thành bộ từ" },
                                fontSize = 11.5.sp,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                    }
                    Text(
                        text = "Xóa hết",
                        fontSize = 12.sp,
                        fontWeight = FontWeight.SemiBold,
                        color = MaterialTheme.colorScheme.primary,
                        modifier = Modifier
                            .clip(RoundedCornerShape(6.dp))
                            .clickable {
                                parsedItems.clear()
                                statusText = ""
                            }
                            .padding(horizontal = 6.dp, vertical = 4.dp)
                    )
                }

                MangTextField(
                    value = deckTitle,
                    onValueChange = { deckTitle = it },
                    label = "Tên bộ từ mới",
                    placeholder = "Bài học $today",
                    leadingIcon = Icons.Rounded.Layers
                )

                MangPrimaryButton(
                    text = "Lưu thành bộ từ mới (${parsedItems.size} thẻ)",
                    icon = Icons.Rounded.Save,
                    onClick = {
                        val valid = parsedItems.filter { it.term.isNotBlank() || it.meaning.isNotBlank() }
                        if (valid.isNotEmpty()) {
                            onSaveDeck(deckTitle.ifBlank { "Bài học $today" }, valid)
                            parsedItems.clear()
                            inputText = ""
                            selectedImages.clear()
                            statusText = ""
                        }
                    },
                    modifier = Modifier.fillMaxWidth()
                )
            }

            // Individual Parsed Cards
            parsedItems.forEachIndexed { idx, item ->
                MangCard(contentPadding = 14.dp, cornerRadius = 14.dp) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Row(
                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Surface(
                                shape = RoundedCornerShape(999.dp),
                                color = MaterialTheme.colorScheme.primaryContainer
                            ) {
                                Text(
                                    text = "#${idx + 1}",
                                    fontWeight = FontWeight.Bold,
                                    fontSize = 11.sp,
                                    color = MaterialTheme.colorScheme.primary,
                                    modifier = Modifier.padding(horizontal = 8.dp, vertical = 3.dp)
                                )
                            }
                            Surface(
                                shape = RoundedCornerShape(999.dp),
                                color = MaterialTheme.colorScheme.surfaceVariant,
                                modifier = Modifier
                                    .clip(RoundedCornerShape(999.dp))
                                    .clickable {
                                        val nextType = when (item.type) {
                                            StudyItemType.Vocabulary -> StudyItemType.Grammar
                                            StudyItemType.Grammar -> StudyItemType.Note
                                            StudyItemType.Note -> StudyItemType.Vocabulary
                                        }
                                        parsedItems[idx] = item.copy(type = nextType)
                                    }
                            ) {
                                Text(
                                    text = item.type.name,
                                    fontWeight = FontWeight.SemiBold,
                                    fontSize = 11.sp,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                                    modifier = Modifier.padding(horizontal = 9.dp, vertical = 3.dp)
                                )
                            }
                        }
                        Surface(
                            modifier = Modifier
                                .size(30.dp)
                                .clip(RoundedCornerShape(999.dp))
                                .clickable { parsedItems.removeAt(idx) },
                            shape = RoundedCornerShape(999.dp),
                            color = MaterialTheme.colorScheme.surfaceVariant
                        ) {
                            Box(contentAlignment = Alignment.Center) {
                                Icon(
                                    Icons.Rounded.DeleteOutline,
                                    contentDescription = "Xóa thẻ",
                                    tint = MaterialTheme.colorScheme.primary,
                                    modifier = Modifier.size(16.dp)
                                )
                            }
                        }
                    }

                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                        MangTextField(
                            value = item.term,
                            onValueChange = { parsedItems[idx] = item.copy(term = it) },
                            label = "Từ / Mẫu câu",
                            placeholder = "覚える",
                            modifier = Modifier.weight(1f)
                        )
                        MangTextField(
                            value = item.reading,
                            onValueChange = { parsedItems[idx] = item.copy(reading = it) },
                            label = "Cách đọc",
                            placeholder = "おぼえる",
                            modifier = Modifier.weight(1f)
                        )
                    }

                    MangTextField(
                        value = item.meaning,
                        onValueChange = { parsedItems[idx] = item.copy(meaning = it) },
                        label = "Nghĩa tiếng Việt",
                        placeholder = "ghi nhớ, nhớ"
                    )

                    MangTextField(
                        value = item.note,
                        onValueChange = { parsedItems[idx] = item.copy(note = it) },
                        label = "Ghi chú (tuỳ chọn)",
                        placeholder = "Động từ nhóm 2..."
                    )
                }
            }
        }
    }
}

private fun compressImageForAi(context: Context, uri: Uri, maxDim: Int = 1600): ByteArray? {
    return runCatching {
        val boundsOpts = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        context.contentResolver.openInputStream(uri)?.use {
            BitmapFactory.decodeStream(it, null, boundsOpts)
        }
        val w = boundsOpts.outWidth
        val h = boundsOpts.outHeight
        if (w <= 0 || h <= 0) {
            return context.contentResolver.openInputStream(uri)?.use { it.readBytes() }
        }

        var sampleSize = 1
        while (w / sampleSize > maxDim * 2 || h / sampleSize > maxDim * 2) {
            sampleSize *= 2
        }

        val decodeOpts = BitmapFactory.Options().apply { inSampleSize = sampleSize }
        val decoded = context.contentResolver.openInputStream(uri)?.use {
            BitmapFactory.decodeStream(it, null, decodeOpts)
        } ?: return null

        val maxActual = max(decoded.width, decoded.height)
        val scaled = if (maxActual > maxDim) {
            val ratio = maxDim.toFloat() / maxActual
            Bitmap.createScaledBitmap(
                decoded,
                (decoded.width * ratio).roundToInt().coerceAtLeast(1),
                (decoded.height * ratio).roundToInt().coerceAtLeast(1),
                true
            ).also { if (it != decoded) decoded.recycle() }
        } else {
            decoded
        }

        ByteArrayOutputStream().use { out ->
            scaled.compress(Bitmap.CompressFormat.JPEG, 85, out)
            scaled.recycle()
            out.toByteArray()
        }
    }.getOrNull()
}
