using System.Windows;
using System.Windows.Media;
using MangJP.Core.Models;
using Microsoft.Win32;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;

namespace MangJP.App.Services;

public static class ThemeManager
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static bool IsSystemLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey, writable: false);
            object? val = key?.GetValue("AppsUseLightTheme");
            if (val is int intVal)
                return intVal != 0;
        }
        catch
        {
            // Default to dark
        }
        return false;
    }

    public static bool ResolveIsLight(AppThemeMode mode) => mode switch
    {
        AppThemeMode.Light => true,
        AppThemeMode.Dark => false,
        _ => IsSystemLightTheme()
    };

    public static string GetThemeLabel(AppThemeMode mode) => mode switch
    {
        AppThemeMode.Light => "☀ Sáng",
        AppThemeMode.Dark => "🌙 Tối",
        _ => "🌓 Hệ thống"
    };

    public static void ApplyTheme(AppThemeMode mode)
    {
        bool isLight = ResolveIsLight(mode);
        var res = System.Windows.Application.Current.Resources;

        if (isLight)
        {
            SetBrush(res, "BgPrimary", "#F8FAFC");
            SetBrush(res, "BgHeader", "#FFFFFF");
            SetBrush(res, "BgSurface", "#FFFFFF");
            SetBrush(res, "BgInput", "#FFFFFF");
            SetBrush(res, "BgCard", "#FFFFFF");
            SetBrush(res, "BgCardHover", "#F1F5F9");
            SetBrush(res, "BgSubCard", "#F8FAFC");
            SetBrush(res, "BgGhost", "#F1F5F9");
            SetBrush(res, "BgGhostHover", "#E2E8F0");
            SetBrush(res, "BorderSubtle", "#E2E8F0");
            SetBrush(res, "BorderDivider", "#EEF2F6");
            SetBrush(res, "BorderFocus", "#E11D48");
            SetBrush(res, "AccentPrimary", "#E11D48");
            SetBrush(res, "AccentPrimaryHover", "#F43F5E");
            SetBrush(res, "AccentButtonFg", "#FFFFFF");
            SetBrush(res, "AccentSoftBg", "#FFF1F2");
            SetBrush(res, "AccentSoftFg", "#BE123C");
            SetBrush(res, "TextPrimary", "#090D16");
            SetBrush(res, "TextSecondary", "#334155");
            SetBrush(res, "TextMuted", "#64748B");
            SetBrush(res, "ScrollThumb", "#CBD5E1");
            SetBrush(res, "DangerFg", "#DC2626");
            SetBrush(res, "DangerBg", "#FEF2F2");
            SetBrush(res, "WarningBg", "#FFFBEB");
            SetBrush(res, "WarningFg", "#B45309");
            SetBrush(res, "InfoBg", "#EFF6FF");
            SetBrush(res, "InfoFg", "#1D4ED8");
            SetBrush(res, "SuccessBg", "#ECFDF5");
            SetBrush(res, "SuccessFg", "#047857");
            SetBrush(res, "ToastSuccessBg", "#ECFDF5");
            SetBrush(res, "ToastSuccessFg", "#065F46");
            SetBrush(res, "ToastErrorBg", "#FEF2F2");
            SetBrush(res, "ToastErrorFg", "#B91C1C");
        }
        else
        {
            SetBrush(res, "BgPrimary", "#0B1120");
            SetBrush(res, "BgHeader", "#0F172A");
            SetBrush(res, "BgSurface", "#111827");
            SetBrush(res, "BgInput", "#0F172A");
            SetBrush(res, "BgCard", "#111827");
            SetBrush(res, "BgCardHover", "#1E293B");
            SetBrush(res, "BgSubCard", "#0B1120");
            SetBrush(res, "BgGhost", "#1E293B");
            SetBrush(res, "BgGhostHover", "#334155");
            SetBrush(res, "BorderSubtle", "#253042");
            SetBrush(res, "BorderDivider", "#192231");
            SetBrush(res, "BorderFocus", "#F43F5E");
            SetBrush(res, "AccentPrimary", "#F43F5E");
            SetBrush(res, "AccentPrimaryHover", "#FB7185");
            SetBrush(res, "AccentButtonFg", "#FFFFFF");
            SetBrush(res, "AccentSoftBg", "#4C0519");
            SetBrush(res, "AccentSoftFg", "#FDA4AF");
            SetBrush(res, "TextPrimary", "#F8FAFC");
            SetBrush(res, "TextSecondary", "#94A3B8");
            SetBrush(res, "TextMuted", "#64748B");
            SetBrush(res, "ScrollThumb", "#334155");
            SetBrush(res, "DangerFg", "#FCA5A5");
            SetBrush(res, "DangerBg", "#450A0A");
            SetBrush(res, "WarningBg", "#451A03");
            SetBrush(res, "WarningFg", "#FCD34D");
            SetBrush(res, "InfoBg", "#172554");
            SetBrush(res, "InfoFg", "#93C5FD");
            SetBrush(res, "SuccessBg", "#064E3B");
            SetBrush(res, "SuccessFg", "#6EE7B7");
            SetBrush(res, "ToastSuccessBg", "#065F46");
            SetBrush(res, "ToastSuccessFg", "#ECFDF5");
            SetBrush(res, "ToastErrorBg", "#7F1D1D");
            SetBrush(res, "ToastErrorFg", "#FECACA");
        }
    }

    private static void SetBrush(ResourceDictionary resources, string key, string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        resources[key] = brush;
    }
}
