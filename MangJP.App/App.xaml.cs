using System.Windows;
using System.Windows.Threading;
using MangJP.App.Services;
using MangJP.Core.Models;
using MangJP.Core.Services;

namespace MangJP.App;

public partial class App : System.Windows.Application
{
    private SingleInstanceService? _singleInstance;
    private TrayIconService? _trayIcon;
    private DispatcherTimer? _reminderTimer;
    private DispatcherTimer? _lessonTimer;
    private readonly HashSet<string> _notifiedLessonKeys = [];
    private DateTime? _lastSrsNotifiedAt;
    private MainWindow? _mainWindow;
    private DatabaseStore? _store;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                string dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MangJP");
                System.IO.Directory.CreateDirectory(dir);
                string log = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {args.Exception}\n\n";
                System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "crash.log"), log);
            }
            catch { }

            System.Windows.MessageBox.Show(
                $"Đã xảy ra lỗi: {args.Exception.Message}\nChi tiết đã được lưu vào %LocalAppData%\\MangJP\\crash.log",
                "MăngJP",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            args.Handled = true;
        };

        _singleInstance = new SingleInstanceService();
        if (!_singleInstance.IsPrimaryInstance)
        {
            SingleInstanceService.SignalPrimaryInstance();
            Shutdown();
            return;
        }

        _store = new DatabaseStore();
        var settings = _store.LoadSettings();
        ThemeManager.ApplyTheme(settings.ThemeMode);

        bool startMinimized = e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
        Views.SplashWindow? splash = null;
        if (!startMinimized)
        {
            splash = new Views.SplashWindow();
            splash.Show();
        }

        _trayIcon = new TrayIconService(
            onOpenRequested: () => Dispatcher.Invoke(() => _mainWindow?.ShowAndActivate()),
            onReviewRequested: () => Dispatcher.Invoke(() =>
            {
                _mainWindow?.ShowAndActivate();
                _mainWindow?.OpenSmartReview();
            }),
            onExitRequested: () => Dispatcher.Invoke(ExitApplication),
            initialTheme: settings.ThemeMode);

        _singleInstance.StartListening(() => Dispatcher.Invoke(() => _mainWindow?.ShowAndActivate()));

        SetupReminderTimer(settings);

        // Load DB asynchronously with 8s safety timeout so SplashScreen never hangs
        var loadTask = Task.Run(() => _store.LoadDatabase());
        _ = Task.WhenAny(loadTask, Task.Delay(8000)).ContinueWith(_ =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                try
                {
                    var preloadedDb = loadTask.IsCompletedSuccessfully ? loadTask.Result : new MangJpDatabase();
                    _mainWindow = new MainWindow(_store, preloadedDb);
                    MainWindow = _mainWindow;

                    if (!startMinimized)
                    {
                        splash?.Close();
                        _mainWindow.ShowAndActivate(skipReload: true);
                    }
                    else
                    {
                        TriggerDueNotificationIfNeeded();
                    }
                }
                catch (Exception ex)
                {
                    splash?.Close();
                    try
                    {
                        string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MangJP");
                        System.IO.Directory.CreateDirectory(dir);
                        System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "crash.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] STARTUP: {ex.GetBaseException()}\n\n");
                    }
                    catch { }
                    System.Windows.MessageBox.Show(
                        $"Lỗi khởi tạo cửa sổ chính:\n{ex.GetBaseException().Message}",
                        "MăngJP",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                    Shutdown();
                }
            });
        });
    }

    public void RefreshReminderTimer(AppSettings settings)
    {
        SetupReminderTimer(settings);
    }

    public void RefreshTrayTheme(AppThemeMode mode)
    {
        _trayIcon?.ApplyTheme(mode);
    }

    private void SetupReminderTimer(AppSettings settings)
    {
        _reminderTimer?.Stop();
        if (settings.NotificationsEnabled)
        {
            int minutes = Math.Clamp(settings.ReminderIntervalMinutes, 30, 720);
            _reminderTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(minutes)
            };
            _reminderTimer.Tick += (_, _) => TriggerDueNotificationIfNeeded();
            _reminderTimer.Start();
        }

        _lessonTimer?.Stop();
        if (settings.StudyTimeReminderEnabled)
        {
            _lessonTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(1)
            };
            _lessonTimer.Tick += (_, _) => CheckUpcomingLessonReminders();
            _lessonTimer.Start();
        }
    }

    public void CheckUpcomingLessonReminders()
    {
        if (_store == null || _trayIcon == null)
            return;

        var settings = _store.LoadSettings();
        if (!settings.StudyTimeReminderEnabled)
            return;

        var db = _store.LoadDatabase();
        var now = DateTime.Now;
        int lead = Math.Clamp(settings.StudyTimeReminderLeadMinutes, 1, 1440);

        foreach (var note in db.LessonNotes)
        {
            var (startDt, _) = GoogleCalendarService.ParseStudyTimeRange(note.StudyDate, note.StudyTime);
            var notifyFrom = startDt.AddMinutes(-lead);
            string key = $"{note.Id}_{note.StudyDate:yyyyMMdd}_{startDt:HHmm}";

            if (now >= notifyFrom && now < startDt && _notifiedLessonKeys.Add(key))
            {
                int minsLeft = Math.Max(1, (int)Math.Ceiling((startDt - now).TotalMinutes));
                string body = FormatStudyReminderBody(settings.StudyTimeReminderTemplate, note, startDt, minsLeft);
                _trayIcon.ShowCustomNotification("MăngJP — Sắp đến giờ học tiếng Nhật", body);
            }
        }
    }

    public void TriggerTestStudyReminder(AppSettings settings)
    {
        if (_trayIcon == null) return;
        var sample = new LessonNote
        {
            Title = "Buổi học N3 — Ngữ pháp & Kanji",
            StudyDate = DateTime.Today,
            StudyTime = DateTime.Now.AddMinutes(settings.StudyTimeReminderLeadMinutes).ToString("HH:mm"),
            PreparationMaterials = "Giáo trình & Bút highlight"
        };
        var (startDt, _) = GoogleCalendarService.ParseStudyTimeRange(sample.StudyDate, sample.StudyTime);
        string body = FormatStudyReminderBody(settings.StudyTimeReminderTemplate, sample, startDt, settings.StudyTimeReminderLeadMinutes);
        _trayIcon.ShowCustomNotification("MăngJP — Sắp đến giờ học tiếng Nhật (Test)", body);
    }

    private static string FormatStudyReminderBody(string template, LessonNote note, DateTime startDt, int minsLeft)
    {
        string tpl = string.IsNullOrWhiteSpace(template)
            ? "Sắp đến giờ học \"{title}\" lúc {time} (còn {minutes} phút)!"
            : template;

        return tpl
            .Replace("{title}", string.IsNullOrWhiteSpace(note.Title) ? "Buổi học tiếng Nhật" : note.Title)
            .Replace("{time}", startDt.ToString("HH:mm"))
            .Replace("{minutes}", minsLeft.ToString())
            .Replace("{prep}", string.IsNullOrWhiteSpace(note.PreparationMaterials) ? "Không có" : note.PreparationMaterials);
    }

    public void TriggerDueNotificationIfNeeded(bool isTest = false)
    {
        if (_store == null || _trayIcon == null)
            return;

        var settings = _store.LoadSettings();
        if (!isTest && !settings.NotificationsEnabled)
            return;

        var now = DateTime.Now;
        if (!isTest)
        {
            // Quiet hours: 23:00 - 07:30 (avoid late-night nagging)
            var tod = now.TimeOfDay;
            if (tod >= TimeSpan.FromHours(23) || tod < TimeSpan.FromMinutes(7 * 60 + 30))
                return;

            int minGap = Math.Clamp(settings.ReminderIntervalMinutes, 30, 720);
            if (_lastSrsNotifiedAt.HasValue && (now - _lastSrsNotifiedAt.Value).TotalMinutes < minGap)
                return;
        }

        var db = _store.LoadDatabase();
        var summary = SpacedRepetitionEngine.GetDueSummary(db.Items, now);
        if (summary.TotalDueCount > 0)
        {
            if (!isTest) _lastSrsNotifiedAt = now;
            _trayIcon.ShowReviewNotification(summary.ForgottenCount, summary.MemorizedDueCount);
        }
        else if (isTest)
        {
            _trayIcon.ShowCustomNotification("MăngJP — Thông báo thử (SRS)", "Hiện chưa có từ nào đến hạn ôn. Thông báo Windows đang hoạt động bình thường!");
        }
    }

    public void CleanupAndShutdown()
    {
        _reminderTimer?.Stop();
        _lessonTimer?.Stop();
        _trayIcon?.Dispose();
        _singleInstance?.Dispose();
        Shutdown();
    }

    public void ExitApplication()
    {
        _reminderTimer?.Stop();
        _lessonTimer?.Stop();
        _trayIcon?.Dispose();
        _singleInstance?.Dispose();
        _mainWindow?.ForceClose();
        Shutdown();
    }
}
