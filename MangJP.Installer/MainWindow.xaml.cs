using System.Windows;
using System.Windows.Forms;

namespace MangJP.Installer;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        InstallDirBox.Text = InstallEngine.DefaultInstallDir;
    }

    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Chọn thư mục cài đặt MăngJP",
            SelectedPath = InstallDirBox.Text
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            InstallDirBox.Text = dlg.SelectedPath;
        }
    }

    private async void OnInstallClick(object sender, RoutedEventArgs e)
    {
        InstallBtn.IsEnabled = false;
        BrowseBtn.IsEnabled = false;
        CancelBtn.IsEnabled = false;

        var options = new InstallOptions(
            InstallDirBox.Text.Trim(),
            DesktopCheck.IsChecked == true,
            StartMenuCheck.IsChecked == true,
            StartupCheck.IsChecked == true,
            LaunchCheck.IsChecked == true);

        try
        {
            await Task.Run(() =>
            {
                InstallEngine.Install(options, status =>
                {
                    Dispatcher.Invoke(() => StatusText.Text = status);
                });
            });

            StatusText.Text = "✅ Cài đặt MăngJP thành công!";
            if (options.LaunchAfterInstall)
            {
                Close();
            }
            else
            {
                CancelBtn.IsEnabled = true;
                CancelBtn.Content = "Hoàn tất";
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = $"❌ Lỗi cài đặt: {ex.Message}";
            InstallBtn.IsEnabled = true;
            BrowseBtn.IsEnabled = true;
            CancelBtn.IsEnabled = true;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();
}
