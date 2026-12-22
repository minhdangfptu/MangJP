package com.mangecosystem.mangjp.ui.screens

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.Button
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.FilterChip
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedTextField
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
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.mangecosystem.mangjp.core.AppSettings

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun PomodoroSheet(
    settings: AppSettings,
    mode: String,
    remainingSeconds: Int,
    running: Boolean,
    reviewsToday: Int,
    onStartPause: () -> Unit,
    onReset: () -> Unit,
    onSelectPreset: (String, Int) -> Unit,
    onSaveGoals: (Int, Int) -> Unit,
    onDismiss: () -> Unit
) {
    var pGoalInput by remember(settings.dailyPomodoroGoal) { mutableStateOf(settings.dailyPomodoroGoal.toString()) }
    var rGoalInput by remember(settings.dailyReviewGoal) { mutableStateOf(settings.dailyReviewGoal.toString()) }

    val mins = remainingSeconds / 60
    val secs = remainingSeconds % 60
    val clock = "%02d:%02d".format(mins, secs)
    val modeLabel = when (mode) {
        "short" -> "Nghỉ ngắn"
        "long" -> "Nghỉ dài"
        else -> "Tập trung"
    }

    ModalBottomSheet(onDismissRequest = onDismiss) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 20.dp)
                .padding(bottom = 28.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text("⏱ Pomodoro & Mục tiêu", style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold)
                Surface(shape = RoundedCornerShape(8.dp), color = MaterialTheme.colorScheme.primaryContainer) {
                    Text(
                        modeLabel,
                        modifier = Modifier.padding(horizontal = 10.dp, vertical = 4.dp),
                        fontSize = 12.sp,
                        fontWeight = FontWeight.Bold,
                        color = MaterialTheme.colorScheme.onPrimaryContainer
                    )
                }
            }

            Text(
                clock,
                fontSize = 48.sp,
                fontWeight = FontWeight.Bold,
                modifier = Modifier.align(Alignment.CenterHorizontally)
            )

            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                FilterChip(selected = mode == "focus" && settings.pomodoroFocusMinutes == 25, onClick = { onSelectPreset("focus", 25) }, label = { Text("25p") }, modifier = Modifier.weight(1f))
                FilterChip(selected = mode == "focus" && settings.pomodoroFocusMinutes == 50, onClick = { onSelectPreset("focus", 50) }, label = { Text("50p") }, modifier = Modifier.weight(1f))
                FilterChip(selected = mode == "short", onClick = { onSelectPreset("short", 5) }, label = { Text("Nghỉ 5p") }, modifier = Modifier.weight(1f))
                FilterChip(selected = mode == "long", onClick = { onSelectPreset("long", 15) }, label = { Text("15p") }, modifier = Modifier.weight(1f))
            }

            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                Button(onClick = onStartPause, modifier = Modifier.weight(1f).height(48.dp), shape = RoundedCornerShape(12.dp)) {
                    Text(if (running) "⏸ Tạm dừng" else "▶ Bắt đầu", fontWeight = FontWeight.Bold)
                }
                FilledTonalButton(onClick = onReset, modifier = Modifier.weight(1f).height(48.dp), shape = RoundedCornerShape(12.dp)) {
                    Text("↺ Đặt lại")
                }
            }

            val pGoal = settings.dailyPomodoroGoal.coerceAtLeast(1)
            val rGoal = settings.dailyReviewGoal.coerceAtLeast(1)
            Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                    Text("Phiên Pomodoro hôm nay", style = MaterialTheme.typography.bodyMedium)
                    Text("${settings.pomodoroSessionsToday} / $pGoal", fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.primary)
                }
                LinearProgressIndicator(
                    progress = { (settings.pomodoroSessionsToday.toFloat() / pGoal.toFloat()).coerceIn(0f, 1f) },
                    modifier = Modifier.fillMaxWidth().height(6.dp).clip(RoundedCornerShape(4.dp))
                )
                Spacer(Modifier.height(4.dp))
                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                    Text("Lượt ôn tập hôm nay", style = MaterialTheme.typography.bodyMedium)
                    Text("$reviewsToday / $rGoal", fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.primary)
                }
                LinearProgressIndicator(
                    progress = { (reviewsToday.toFloat() / rGoal.toFloat()).coerceIn(0f, 1f) },
                    modifier = Modifier.fillMaxWidth().height(6.dp).clip(RoundedCornerShape(4.dp))
                )
            }

            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                OutlinedTextField(
                    value = pGoalInput,
                    onValueChange = { pGoalInput = it.filter(Char::isDigit) },
                    label = { Text("Phiên/ngày") },
                    singleLine = true,
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                    modifier = Modifier.weight(1f)
                )
                OutlinedTextField(
                    value = rGoalInput,
                    onValueChange = { rGoalInput = it.filter(Char::isDigit) },
                    label = { Text("Lượt ôn/ngày") },
                    singleLine = true,
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                    modifier = Modifier.weight(1f)
                )
                Button(
                    onClick = { onSaveGoals(pGoalInput.toIntOrNull() ?: 4, rGoalInput.toIntOrNull() ?: 30) },
                    shape = RoundedCornerShape(12.dp)
                ) {
                    Text("Lưu")
                }
            }
        }
    }
}
