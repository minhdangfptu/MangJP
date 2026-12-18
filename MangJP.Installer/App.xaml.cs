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

        var win = new MainWindow();
        MainWindow = win;
        win.Show();
    }
}
