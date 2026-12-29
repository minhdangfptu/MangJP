using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using ProgressBar = System.Windows.Controls.ProgressBar;

namespace MangJP.App.Views;

/// <summary>
/// Modal dialog notifying the user about a newer GitHub Release, with one-click download &amp; install.
/// </summary>
public sealed class UpdateDialog : Window
{
    private readonly AppUpdateInfo _update;
    private readonly Action _onLaunchAndExit;
    private readonly ProgressBar _progressBar;
    private readonly TextBlock _statusText;
    private readonly Button _updateBtn;
    private readonly Button _laterBtn;
    private CancellationTokenSource? _downloadCts;
    private bool _isDownloading;

    public UpdateDialog(Window? owner, string currentVersionDisplay, AppUpdateInfo update, Action onLaunchAndExit)
    {
        Owner = owner;
        _update = update;
        _onLaunchAndExit = onLaunchAndExit;

        var curParsed = AppUpdateService.ParseVersion(currentVersionDisplay);
        string curText = curParsed != null ? $"{curParsed.Major}.{curParsed.Minor}.{curParsed.Build}" : currentVersionDisplay;

        Title = $"Cập nhật MăngJP — Phiên bản {update.LatestVersion}";
        Width = 520;
        MinHeight = 320;
        MaxHeight = 580;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)FindResource("BgPrimary");
        Foreground = (Brush)FindResource("TextPrimary");

        var root = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };

        // Header badge + title
        var badge = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 5, 12, 5),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10)
        };
        badge.SetResourceReference(Border.BackgroundProperty, "SuccessBg");
        var badgeText = new TextBlock
        {
            Text = "🎉 Đã có phiên bản mới",
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        badgeText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
        badge.Child = badgeText;
        root.Children.Add(badge);

        root.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(update.ReleaseName) ? $"MăngJP {update.TagName}" : update.ReleaseName,
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)FindResource("TextPrimary"),
            TextWrapping = TextWrapping.Wrap
        });

        string sizeLabel = update.InstallerSizeBytes > 0
            ? $" · {update.InstallerSizeBytes / (1024.0 * 1024.0):0.0} MB"
            : string.Empty;
        root.Children.Add(new TextBlock
        {
            Text = $"Phiên bản hiện tại: {curText}  →  Mới nhất: {update.LatestVersion}{sizeLabel}",
            FontSize = 12.5,
            Foreground = (Brush)FindResource("TextSecondary"),
            Margin = new Thickness(0, 4, 0, 14)
        });

        // Release notes box
        var notesCard = new Border
        {
            Background = (Brush)FindResource("BgCard"),
            BorderBrush = (Brush)FindResource("BorderDivider"),
            BorderThickness = new Thickness(0.75),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 0, 0, 14),
            MaxHeight = 220
        };
        var notesStack = new StackPanel();
        notesStack.Children.Add(new TextBlock
        {
            Text = "Nội dung cập nhật",
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)FindResource("TextMuted"),
            Margin = new Thickness(0, 0, 0, 6)
        });
        var notesScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 170
        };
        string cleanNotes = string.Join("\n",
            (update.ReleaseNotes ?? string.Empty)
                .Split('\n')
                .Where(l => !l.TrimStart().StartsWith("**Full Changelog**:", StringComparison.OrdinalIgnoreCase))
                .Select(l => l.TrimEnd())).Trim();

        notesScroll.Content = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(cleanNotes)
                ? "Bản cập nhật cải thiện hiệu năng, độ ổn định và bổ sung tính năng mới."
                : cleanNotes,
            FontSize = 12.5,
            LineHeight = 19,
            Foreground = (Brush)FindResource("TextPrimary"),
            TextWrapping = TextWrapping.Wrap
        };
        notesStack.Children.Add(notesScroll);
        notesCard.Child = notesStack;
        root.Children.Add(notesCard);

        // Progress bar (hidden until downloading)
        _progressBar = new ProgressBar
        {
            Height = 8,
            Minimum = 0,
            Maximum = 100,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 6)
        };
        root.Children.Add(_progressBar);

        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = (Brush)FindResource("TextSecondary"),
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 12),
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_statusText);

        // Action buttons
        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(0, 4, 0, 0)
        };

        _laterBtn = new Button
        {
            Content = "Để sau",
            Style = (Style)FindResource("GhostButtonStyle"),
            Height = 36,
            Padding = new Thickness(14, 0, 14, 0),
            Margin = new Thickness(0, 0, 8, 0)
        };
        _laterBtn.Click += (_, _) =>
        {
            _downloadCts?.Cancel();
            Close();
        };

        _updateBtn = new Button
        {
            Content = string.IsNullOrWhiteSpace(update.InstallerDownloadUrl)
                ? "🌐 Mở trang tải"
                : "⬇ Cập nhật ngay",
            Style = (Style)FindResource("PrimaryButtonStyle"),
            Height = 36,
            Padding = new Thickness(16, 0, 16, 0)
        };
        _updateBtn.Click += OnUpdateClick;

        btnRow.Children.Add(_laterBtn);
        btnRow.Children.Add(_updateBtn);
        root.Children.Add(btnRow);

        Content = root;

        Closing += (_, _) => _downloadCts?.Cancel();
    }

    private async void OnUpdateClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_update.InstallerDownloadUrl))
        {
            OpenUrl(_update.HtmlUrl);
            Close();
            return;
        }

        if (_isDownloading) return;
        _isDownloading = true;
        _updateBtn.IsEnabled = false;
        _laterBtn.Content = "Hủy";
        _progressBar.Visibility = Visibility.Visible;
        _progressBar.IsIndeterminate = _update.InstallerSizeBytes <= 0;
        _statusText.Visibility = Visibility.Visible;
        _statusText.Text = "Đang chuẩn bị tải bộ cài mới...";

        _downloadCts = new CancellationTokenSource();
        string destPath = Path.Combine(Path.GetTempPath(), $"MangJP-Installer-{_update.LatestVersion}.exe");

        try
        {
            var progress = new Progress<(long Downloaded, long Total)>(p =>
            {
                if (p.Total > 0)
                {
                    _progressBar.IsIndeterminate = false;
                    double pct = Math.Clamp(p.Downloaded * 100.0 / p.Total, 0, 100);
                    _progressBar.Value = pct;
                    _statusText.Text = $"Đang tải xuống... {pct:0}% ({p.Downloaded / (1024.0 * 1024.0):0.0} / {p.Total / (1024.0 * 1024.0):0.0} MB)";
                }
                else
                {
                    _statusText.Text = $"Đang tải xuống... {p.Downloaded / (1024.0 * 1024.0):0.0} MB";
                }
            });

            await AppUpdateService.DownloadInstallerAsync(_update.InstallerDownloadUrl, destPath, progress, _downloadCts.Token);

            _statusText.Text = "✅ Tải xong! Đang tự động cập nhật và khởi động lại...";
            string installDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            Process.Start(new ProcessStartInfo(destPath)
            {
                Arguments = $"--auto-update --dir \"{installDir}\"",
                UseShellExecute = true
            });
            _onLaunchAndExit();
        }
        catch (OperationCanceledException)
        {
            _statusText.Text = "Đã hủy tải cập nhật.";
        }
        catch (Exception ex)
        {
            _progressBar.Visibility = Visibility.Collapsed;
            _statusText.Text = $"❌ Không tải được bộ cài: {ex.Message}";
            _updateBtn.IsEnabled = true;
            _laterBtn.Content = "Để sau";
            _isDownloading = false;
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { }
    }
}
