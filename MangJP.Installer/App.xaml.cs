using System.Windows;
using MessageBox = System.Windows.MessageBox;

namespace MangJP.Installer;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool isUninstall = e.Args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase));
        if (isUninstall)
        {
            bool silent = e.Args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase));
            if (!silent)
            {
                var confirm = MessageBox.Show(
                    "Bạn có chắc chắn muốn gỡ cài đặt phần mềm MăngJP khỏi máy tính?\n(Dữ liệu học tập cá nhân trong AppData vẫn được giữ an toàn.)",
                    "Gỡ cài đặt MăngJP",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (confirm != MessageBoxResult.Yes)
                {
                    Shutdown(0);
                    return;
                }
            }

            try
            {
                InstallEngine.Uninstall();
                if (!silent)
                {
                    MessageBox.Show(
                        "Đã gỡ cài đặt MăngJP thành công!",
                        "Gỡ cài đặt MăngJP",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                if (!silent)
                {
                    MessageBox.Show(
                        $"Không thể gỡ cài đặt hoàn toàn: {ex.Message}",
                        "Lỗi gỡ cài đặt",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }

            Shutdown(0);
            return;
        }

        bool isAutoUpdate = e.Args.Any(a => a.Equals("--auto-update", StringComparison.OrdinalIgnoreCase));
        if (isAutoUpdate)
        {
            string targetDir = InstallEngine.DefaultInstallDir;
            for (int i = 0; i < e.Args.Length - 1; i++)
            {
                if (e.Args[i].Equals("--dir", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(e.Args[i + 1]))
                {
                    targetDir = e.Args[i + 1].Trim().Trim('"');
                    break;
                }
            }

            try
            {
                // Give the previous MangJP process a moment to release file handles.
                Thread.Sleep(700);
                var opts = new InstallOptions(targetDir, false, false, false, true);
                InstallEngine.Install(opts, _ => { });
                Shutdown(0);
                return;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Cập nhật tự động gặp lỗi: {ex.Message}\nBạn có thể nhấn Cài đặt để cập nhật thủ công.",
                    "Cập nhật MăngJP",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        var win = new MainWindow();
        MainWindow = win;
        win.Show();
    }
}
