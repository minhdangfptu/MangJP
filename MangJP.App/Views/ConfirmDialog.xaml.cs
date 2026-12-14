using System.Windows;

namespace MangJP.App.Views;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string message, string confirmLabel = "Xác nhận")
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        ConfirmBtn.Content = confirmLabel;
    }

    public static bool Show(Window? owner, string title, string message, string confirmLabel = "Xác nhận")
    {
        var dlg = new ConfirmDialog(title, message, confirmLabel)
        {
            Owner = owner
        };
        return dlg.ShowDialog() == true;
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
