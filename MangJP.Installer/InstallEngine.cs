using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32;

namespace MangJP.Installer;

public sealed record InstallOptions(
    string InstallDir,
    bool CreateDesktopShortcut,
    bool CreateStartMenuShortcut,
    bool LaunchAtStartup,
    bool LaunchAfterInstall);

public static class InstallEngine
{
    private const string AppDisplayName = "MăngJP";
    private const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MangJP";
    private const string StartupRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupValueName = "MangJP";

    public static string DefaultInstallDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs",
        "MangJP");

    public static void Install(InstallOptions options, Action<string> reportStatus)
    {
        reportStatus("Đang kiểm tra tiến trình đang chạy...");
        StopRunningInstances();

        reportStatus("Đang giải nén tệp ứng dụng MăngJP...");
        Directory.CreateDirectory(options.InstallDir);

        using Stream? zipStream = GetEmbeddedPayloadStream();
        if (zipStream == null)
            throw new InvalidOperationException("Không tìm thấy gói dữ liệu cài đặt (app.zip).");

        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Read))
        {
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name))
                    continue;

                string destPath = Path.GetFullPath(Path.Combine(options.InstallDir, entry.FullName));
                if (!destPath.StartsWith(Path.GetFullPath(options.InstallDir), StringComparison.OrdinalIgnoreCase))
                    continue;

                Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
                entry.ExtractToFile(destPath, overwrite: true);
            }
        }

        string exePath = Path.Combine(options.InstallDir, "MangJP.exe");
        if (!File.Exists(exePath))
            throw new FileNotFoundException("Không tìm thấy MangJP.exe sau khi giải nén.", exePath);

        try
        {
            string appDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MangJP");
            Directory.CreateDirectory(appDataDir);
            File.WriteAllText(Path.Combine(appDataDir, ".just_installed"), DateTime.UtcNow.ToString("O"));
        }
        catch { }

        if (options.CreateDesktopShortcut)
        {
            reportStatus("Đang tạo shortcut trên Desktop...");
            string desktopLink = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                $"{AppDisplayName}.lnk");
            CreateShortcut(desktopLink, exePath, options.InstallDir, "MăngJP — Học tiếng Nhật thông minh (Quizlet Premium + Gemini AI)");
        }

        if (options.CreateStartMenuShortcut)
        {
            reportStatus("Đang tạo shortcut trong Start Menu...");
            string startMenuDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                AppDisplayName);
            Directory.CreateDirectory(startMenuDir);
            CreateShortcut(
                Path.Combine(startMenuDir, $"{AppDisplayName}.lnk"),
                exePath,
                options.InstallDir,
                "MăngJP — Học tiếng Nhật thông minh");
        }

        if (options.LaunchAtStartup)
        {
            reportStatus("Đang cấu hình khởi động cùng Windows...");
            using var runKey = Registry.CurrentUser.CreateSubKey(StartupRegKey);
            runKey.SetValue(StartupValueName, $"\"{exePath}\" --minimized");
        }

        reportStatus("Đang đăng ký thông tin ứng dụng trên Windows...");
        string uninstallExe = Path.Combine(options.InstallDir, "Uninstall.exe");
        try
        {
            string? selfExe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(selfExe) && File.Exists(selfExe) &&
                !string.Equals(Path.GetFullPath(selfExe), Path.GetFullPath(uninstallExe), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(selfExe, uninstallExe, overwrite: true);
            }
        }
        catch { }
        RegisterUninstallEntry(options.InstallDir, exePath, uninstallExe);

        if (options.LaunchAfterInstall)
        {
            reportStatus("Đang khởi chạy MăngJP...");
            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = options.InstallDir,
                UseShellExecute = true
            });
        }
    }

    private static Stream? GetEmbeddedPayloadStream()
    {
        var asm = Assembly.GetExecutingAssembly();
        string? name = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("app.zip", StringComparison.OrdinalIgnoreCase));
        return name == null ? null : asm.GetManifestResourceStream(name);
    }

    private static void StopRunningInstances()
    {
        foreach (var proc in Process.GetProcessesByName("MangJP"))
        {
            try
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(3000);
            }
            catch { }
        }
    }

    private static void RegisterUninstallEntry(string installDir, string exePath, string uninstallExePath)
    {
        try
        {
            var asmVer = Assembly.GetExecutingAssembly().GetName().Version;
            string displayVer = asmVer != null ? $"{asmVer.Major}.{asmVer.Minor}.{asmVer.Build}" : "1.9.29";

            long totalBytes = 0;
            try
            {
                foreach (var f in Directory.GetFiles(installDir, "*", SearchOption.AllDirectories))
                    totalBytes += new FileInfo(f).Length;
            }
            catch { }
            int sizeKb = Math.Max(1024, (int)(totalBytes / 1024));

            using var key = Registry.CurrentUser.CreateSubKey(UninstallRegKey);
            key.SetValue("DisplayName", AppDisplayName);
            key.SetValue("DisplayVersion", displayVer);
            key.SetValue("Publisher", "Măng Định Ecosystems");
            key.SetValue("InstallLocation", installDir);
            key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            key.SetValue("DisplayIcon", $"{exePath},0");
            key.SetValue("EstimatedSize", sizeKb, RegistryValueKind.DWord);
            key.SetValue("UninstallString", $"\"{uninstallExePath}\" --uninstall");
            key.SetValue("QuietUninstallString", $"\"{uninstallExePath}\" --uninstall --silent");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
        catch { }
    }

    public static void Uninstall()
    {
        StopRunningInstances();

        string? installDir = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallRegKey, writable: false);
            installDir = key?.GetValue("InstallLocation")?.ToString();
        }
        catch { }
        if (string.IsNullOrWhiteSpace(installDir))
            installDir = DefaultInstallDir;

        try
        {
            string desktopLink = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                $"{AppDisplayName}.lnk");
            if (File.Exists(desktopLink)) File.Delete(desktopLink);
        }
        catch { }

        try
        {
            string startMenuDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                AppDisplayName);
            if (Directory.Exists(startMenuDir)) Directory.Delete(startMenuDir, recursive: true);
        }
        catch { }

        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(StartupRegKey, writable: true);
            runKey?.DeleteValue(StartupValueName, throwOnMissingValue: false);
        }
        catch { }

        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, throwOnMissingSubKey: false);
        }
        catch { }

        if (Directory.Exists(installDir))
        {
            try
            {
                string escapedDir = installDir.Replace("\"", "");
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c ping 127.0.0.1 -n 2 > nul & rmdir /s /q \"{escapedDir}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
            }
            catch { }
        }
    }

    private static void CreateShortcut(string shortcutPath, string targetPath, string workingDir, string description)
    {
        var link = (IShellLink)new ShellLink();
        link.SetPath(targetPath);
        link.SetWorkingDirectory(workingDir);
        link.SetDescription(description);
        link.SetIconLocation(targetPath, 0);

        var file = (IPersistFile)link;
        file.Save(shortcutPath, false);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLink
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, out IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
