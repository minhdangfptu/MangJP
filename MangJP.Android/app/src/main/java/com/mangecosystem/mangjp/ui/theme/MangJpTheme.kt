package com.mangecosystem.mangjp.ui.theme

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import com.mangecosystem.mangjp.core.AppThemeMode

object MangColors {
    val RedPrimaryLight = Color(0xFFE11D48)
    val RedPrimaryDark = Color(0xFFF43F5E)
    val RedSoftLight = Color(0xFFFFF1F2)
    val RedSoftDark = Color(0xFF4C0519)
    val RedSoftFgLight = Color(0xFFBE123C)
    val RedSoftFgDark = Color(0xFFFDA4AF)

    val SuccessGreen = Color(0xFF10B981)
    val SuccessBgLight = Color(0xFFECFDF5)
    val SuccessFgLight = Color(0xFF065F46)
    val SuccessBgDark = Color(0xFF064E3B)
    val SuccessFgDark = Color(0xFF6EE7B7)

    val WarningAmberLight = Color(0xFFD97706)
    val WarningAmberDark = Color(0xFFFBBF24)
    val WarningBgLight = Color(0xFFFFFBEB)
    val WarningBgDark = Color(0xFF451A03)

    val BlueInfoLight = Color(0xFF2563EB)
    val BlueInfoBgLight = Color(0xFFEFF6FF)

    val BorderLight = Color(0xFFE2E8F0)
    val BorderDark = Color(0xFF263244)
    val InputBgLight = Color(0xFFF8FAFC)
    val InputBgDark = Color(0xFF1A2332)
}

private val LightColors = lightColorScheme(
    primary = MangColors.RedPrimaryLight,
    onPrimary = Color.White,
    primaryContainer = MangColors.RedSoftLight,
    onPrimaryContainer = MangColors.RedSoftFgLight,
    secondary = Color(0xFF334155),
    onSecondary = Color.White,
    secondaryContainer = Color(0xFFE2E8F0),
    onSecondaryContainer = Color(0xFF0F172A),
    tertiary = MangColors.BlueInfoLight,
    onTertiary = Color.White,
    tertiaryContainer = MangColors.BlueInfoBgLight,
    onTertiaryContainer = Color(0xFF1E3A8A),
    background = Color(0xFFF2F5F9),
    onBackground = Color(0xFF0F172A),
    surface = Color(0xFFFFFFFF),
    onSurface = Color(0xFF0F172A),
    surfaceVariant = Color(0xFFF1F5F9),
    onSurfaceVariant = Color(0xFF64748B),
    surfaceContainerLowest = Color(0xFFFFFFFF),
    surfaceContainerLow = Color(0xFFF8FAFC),
    surfaceContainer = Color(0xFFF1F5F9),
    surfaceContainerHigh = Color(0xFFE9EEF5),
    surfaceContainerHighest = Color(0xFFE2E8F0),
    surfaceTint = Color.Transparent,
    outline = MangColors.BorderLight,
    outlineVariant = Color(0xFFE2E8F0),
    error = Color(0xFFDC2626),
    errorContainer = Color(0xFFFEF2F2),
    onErrorContainer = Color(0xFFB91C1C)
)

private val DarkColors = darkColorScheme(
    primary = MangColors.RedPrimaryDark,
    onPrimary = Color.White,
    primaryContainer = MangColors.RedSoftDark,
    onPrimaryContainer = MangColors.RedSoftFgDark,
    secondary = Color(0xFF94A3B8),
    onSecondary = Color(0xFF0F172A),
    secondaryContainer = Color(0xFF253248),
    onSecondaryContainer = Color(0xFFF1F5F9),
    tertiary = Color(0xFF60A5FA),
    onTertiary = Color(0xFF0B1120),
    tertiaryContainer = Color(0xFF172554),
    onTertiaryContainer = Color(0xFFBFDBFE),
    background = Color(0xFF0B1120),
    onBackground = Color(0xFFF8FAFC),
    surface = Color(0xFF131C2E),
    onSurface = Color(0xFFF8FAFC),
    surfaceVariant = Color(0xFF1E293B),
    onSurfaceVariant = Color(0xFF94A3B8),
    surfaceContainerLowest = Color(0xFF0B1120),
    surfaceContainerLow = Color(0xFF111A2B),
    surfaceContainer = Color(0xFF162033),
    surfaceContainerHigh = Color(0xFF1E293B),
    surfaceContainerHighest = Color(0xFF263349),
    surfaceTint = Color.Transparent,
    outline = MangColors.BorderDark,
    outlineVariant = Color(0xFF263244),
    error = Color(0xFFFCA5A5),
    errorContainer = Color(0xFF450A0A),
    onErrorContainer = Color(0xFFFECACA)
)

@Composable
fun MangJpTheme(
    themeMode: AppThemeMode = AppThemeMode.System,
    content: @Composable () -> Unit
) {
    val isDark = when (themeMode) {
        AppThemeMode.Dark -> true
        AppThemeMode.Light -> false
        AppThemeMode.System -> isSystemInDarkTheme()
    }
    MaterialTheme(
        colorScheme = if (isDark) DarkColors else LightColors,
        content = content
    )
}
