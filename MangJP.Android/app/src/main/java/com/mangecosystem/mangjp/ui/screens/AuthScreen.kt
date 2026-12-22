package com.mangecosystem.mangjp.ui.screens

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Badge
import androidx.compose.material.icons.rounded.Email
import androidx.compose.material.icons.rounded.Lock
import androidx.compose.material.icons.rounded.Person
import androidx.compose.material.icons.rounded.Visibility
import androidx.compose.material.icons.rounded.VisibilityOff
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
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.mangecosystem.mangjp.R
import com.mangecosystem.mangjp.ui.components.MangCard
import com.mangecosystem.mangjp.ui.components.MangPillChip
import com.mangecosystem.mangjp.ui.components.MangPrimaryButton
import com.mangecosystem.mangjp.ui.components.MangTextField

@Composable
fun AuthScreen(
    isBusy: Boolean,
    errorMessage: String?,
    onLogin: (String, String) -> Unit,
    onRegister: (String, String, String, String) -> Unit,
    onContinueAsGuest: () -> Unit
) {
    var isRegisterMode by remember { mutableStateOf(false) }
    var username by remember { mutableStateOf("") }
    var fullName by remember { mutableStateOf("") }
    var email by remember { mutableStateOf("") }
    var password by remember { mutableStateOf("") }
    var confirmPassword by remember { mutableStateOf("") }
    var showPassword by remember { mutableStateOf(false) }
    var showConfirmPassword by remember { mutableStateOf(false) }
    var showForgotInfo by remember { mutableStateOf(false) }
    var localError by remember { mutableStateOf<String?>(null) }

    val displayError = localError ?: errorMessage

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(MaterialTheme.colorScheme.background)
            .statusBarsPadding()
            .imePadding()
            .verticalScroll(rememberScrollState())
            .padding(20.dp),
        contentAlignment = Alignment.Center
    ) {
        Column(
            modifier = Modifier.fillMaxWidth(),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(16.dp)
        ) {
            Image(
                painter = painterResource(R.drawable.mangjp_logo),
                contentDescription = "MăngJP Logo",
                modifier = Modifier.size(64.dp)
            )
            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                Text(
                    text = "MăngJP",
                    fontSize = 24.sp,
                    fontWeight = FontWeight.Bold,
                    color = MaterialTheme.colorScheme.onBackground
                )
                Text(
                    text = "Đăng nhập hoặc tạo tài khoản Măng Ecosystem",
                    fontSize = 12.5.sp,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    textAlign = TextAlign.Center
                )
            }

            MangCard(contentPadding = 18.dp, cornerRadius = 18.dp) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    MangPillChip(
                        label = "Đăng nhập",
                        selected = !isRegisterMode,
                        onClick = {
                            isRegisterMode = false
                            localError = null
                        },
                        modifier = Modifier.weight(1f)
                    )
                    MangPillChip(
                        label = "Đăng ký",
                        selected = isRegisterMode,
                        onClick = {
                            isRegisterMode = true
                            localError = null
                        },
                        modifier = Modifier.weight(1f)
                    )
                }

                MangTextField(
                    value = username,
                    onValueChange = { username = it; localError = null },
                    label = if (isRegisterMode) "Tên đăng nhập" else "Tên đăng nhập hoặc Email",
                    placeholder = if (isRegisterMode) "VD: minhdang" else "Nhập tên đăng nhập hoặc email",
                    leadingIcon = Icons.Rounded.Person
                )

                if (isRegisterMode) {
                    MangTextField(
                        value = fullName,
                        onValueChange = { fullName = it; localError = null },
                        label = "Tên đầy đủ",
                        placeholder = "VD: Nguyễn Minh Đặng",
                        leadingIcon = Icons.Rounded.Badge
                    )
                    MangTextField(
                        value = email,
                        onValueChange = { email = it; localError = null },
                        label = "Email",
                        placeholder = "name@example.com",
                        leadingIcon = Icons.Rounded.Email
                    )
                }

                MangTextField(
                    value = password,
                    onValueChange = { password = it; localError = null },
                    label = "Mật khẩu",
                    placeholder = if (isRegisterMode) "Từ 6 ký tự trở lên" else "Nhập mật khẩu",
                    leadingIcon = Icons.Rounded.Lock,
                    visualTransformation = if (showPassword) VisualTransformation.None else PasswordVisualTransformation(),
                    trailing = {
                        Icon(
                            if (showPassword) Icons.Rounded.VisibilityOff else Icons.Rounded.Visibility,
                            contentDescription = if (showPassword) "Ẩn mật khẩu" else "Hiện mật khẩu",
                            tint = MaterialTheme.colorScheme.onSurfaceVariant,
                            modifier = Modifier
                                .size(20.dp)
                                .clickable { showPassword = !showPassword }
                        )
                    }
                )

                if (isRegisterMode) {
                    MangTextField(
                        value = confirmPassword,
                        onValueChange = { confirmPassword = it; localError = null },
                        label = "Nhập lại mật khẩu",
                        placeholder = "Nhập lại mật khẩu",
                        leadingIcon = Icons.Rounded.Lock,
                        visualTransformation = if (showConfirmPassword) VisualTransformation.None else PasswordVisualTransformation(),
                        trailing = {
                            Icon(
                                if (showConfirmPassword) Icons.Rounded.VisibilityOff else Icons.Rounded.Visibility,
                                contentDescription = if (showConfirmPassword) "Ẩn mật khẩu" else "Hiện mật khẩu",
                                tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                modifier = Modifier
                                    .size(20.dp)
                                    .clickable { showConfirmPassword = !showConfirmPassword }
                            )
                        }
                    )
                }

                if (!displayError.isNullOrBlank()) {
                    Surface(
                        shape = RoundedCornerShape(10.dp),
                        color = MaterialTheme.colorScheme.errorContainer,
                        border = BorderStroke(0.75.dp, MaterialTheme.colorScheme.error.copy(alpha = 0.5f)),
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        Text(
                            text = displayError,
                            fontSize = 12.5.sp,
                            fontWeight = FontWeight.SemiBold,
                            color = MaterialTheme.colorScheme.onErrorContainer,
                            modifier = Modifier.padding(horizontal = 12.dp, vertical = 9.dp)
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

                MangPrimaryButton(
                    text = if (isBusy) "Đang xử lý..." else if (isRegisterMode) "Tạo tài khoản" else "Đăng nhập",
                    enabled = !isBusy,
                    onClick = {
                        if (isRegisterMode) {
                            if (password != confirmPassword) {
                                localError = "Mật khẩu nhập lại không khớp."
                            } else {
                                localError = null
                                onRegister(username, fullName, email, password)
                            }
                        } else {
                            localError = null
                            onLogin(username, password)
                        }
                    },
                    modifier = Modifier.fillMaxWidth()
                )

                if (!isRegisterMode) {
                    Text(
                        text = if (showForgotInfo) "Ẩn thông tin hỗ trợ" else "Quên mật khẩu?",
                        fontSize = 12.5.sp,
                        fontWeight = FontWeight.SemiBold,
                        color = MaterialTheme.colorScheme.primary,
                        modifier = Modifier
                            .align(Alignment.CenterHorizontally)
                            .clip(RoundedCornerShape(8.dp))
                            .clickable { showForgotInfo = !showForgotInfo }
                            .padding(horizontal = 8.dp, vertical = 4.dp)
                    )
                    if (showForgotInfo) {
                        Surface(
                            shape = RoundedCornerShape(10.dp),
                            color = MaterialTheme.colorScheme.surfaceVariant,
                            border = BorderStroke(0.75.dp, MaterialTheme.colorScheme.outline),
                            modifier = Modifier.fillMaxWidth()
                        ) {
                            Column(
                                modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp),
                                verticalArrangement = Arrangement.spacedBy(2.dp)
                            ) {
                                Text(
                                    text = "Liên hệ Admin để cấp lại mật khẩu",
                                    fontSize = 12.5.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = MaterialTheme.colorScheme.onSurface
                                )
                                Text(
                                    text = "${com.mangecosystem.mangjp.core.AppSettings.ADMIN_DISPLAY_NAME} · ${com.mangecosystem.mangjp.core.AppSettings.ADMIN_PHONE}",
                                    fontSize = 12.sp,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant
                                )
                            }
                        }
                    }
                }
            }

            Text(
                text = "Tiếp tục với tư cách khách →",
                fontSize = 13.sp,
                fontWeight = FontWeight.SemiBold,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier
                    .clip(RoundedCornerShape(8.dp))
                    .clickable { onContinueAsGuest() }
                    .padding(horizontal = 12.dp, vertical = 6.dp)
            )
        }
    }
}
