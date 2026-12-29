using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;
using Orientation = System.Windows.Controls.Orientation;
using UserControl = System.Windows.Controls.UserControl;

namespace MangJP.App.Views;

public partial class AdminView : UserControl
{
    private DatabaseStore? _store;
    private AdminService? _adminService;
    private AppSettings _settings = new();
    private string _appVersion = string.Empty;
    private bool _isUnlocked;
    private AdminSystemOverview? _overview;

    public Func<Task<(bool Success, string Message)>>? OnTestMongoRequested { get; set; }
    public Func<string, string, Task>? OnMongoConfigSaved { get; set; }
    public Action? OnOpenSettingsRequested { get; set; }
    public Action<string, string>? OnSystemGeminiSaved { get; set; }
    public Action<string, bool>? ShowToast { get; set; }

    public AdminView()
    {
        InitializeComponent();
    }

    public void Initialize(DatabaseStore store, AppSettings settings, string appVersion)
    {
        _store = store;
        _adminService ??= new AdminService(store);
        _settings = settings;
        _appVersion = appVersion;

        if (string.Equals(_settings.CurrentUsername, AuthService.BuiltInAdminUsername, StringComparison.OrdinalIgnoreCase))
            _isUnlocked = true;

        UpdateGateVisibility();
        if (_isUnlocked)
            _ = RefreshOverviewAsync();
    }

    private void UpdateGateVisibility()
    {
        AdminGatePanel.Visibility = _isUnlocked ? Visibility.Collapsed : Visibility.Visible;
        AdminConsolePanel.Visibility = _isUnlocked ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAdminPwdKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            TryUnlockAdmin();
    }

    private void OnAdminUnlockClick(object sender, RoutedEventArgs e) => TryUnlockAdmin();

    private void TryUnlockAdmin()
    {
        string user = AdminUserBox.Text.Trim();
        string pwd = AdminPwdBox.Password;
        if (!AuthService.VerifyBuiltInAdmin(user, pwd))
        {
            AdminGateErrorText.Text = "Sai tài khoản hoặc mật khẩu Quản trị viên.";
            AdminGateErrorText.Visibility = Visibility.Visible;
            return;
        }

        AdminGateErrorText.Visibility = Visibility.Collapsed;
        AdminPwdBox.Password = string.Empty;
        _isUnlocked = true;
        UpdateGateVisibility();
        ShowToast?.Invoke("🛡 Đã mở khóa quyền Quản trị Hệ thống!", true);
        _ = RefreshOverviewAsync();
    }

    private void OnLockAdminClick(object sender, RoutedEventArgs e)
    {
        _isUnlocked = false;
        UpdateGateVisibility();
        ShowToast?.Invoke("🔒 Đã khóa khu vực Quản trị.", true);
    }

    private async void OnRefreshAdminClick(object sender, RoutedEventArgs e) => await RefreshOverviewAsync();

    public async Task RefreshOverviewAsync()
    {
        if (_adminService == null || !_isUnlocked) return;

        AdminProgressBar.Visibility = Visibility.Visible;
        try
        {
            AdminMongoUriBox.Text = _settings.MongoConnectionString ?? string.Empty;
            AdminMongoDbNameBox.Text = string.IsNullOrWhiteSpace(_settings.MongoDatabaseName)
                ? "HocNhatCungMangJP"
                : _settings.MongoDatabaseName;

            _overview = await _adminService.LoadOverviewAsync(_settings);
            AdminMongoStatusText.Text = _overview.IsMongoConnected
                ? $"✅ Đang kết nối tới {_settings.MongoDatabaseName}"
                : "⚠ Chưa kết nối Server Cơ sở dữ liệu.";
            SystemAppConfig? sysCfg = _store != null ? await _store.GetSystemAppConfigAsync(_settings) : null;
            if (sysCfg != null)
            {
                AdminGeminiApiKeyBox.Text = sysCfg.GeminiApiKey;
                AdminGeminiModelComboBox.Text = string.IsNullOrWhiteSpace(sysCfg.GeminiModel)
                    ? "gemini-3-flash-preview"
                    : sysCfg.GeminiModel;
                AdminGoogleSearchKeyBox.Text = sysCfg.GoogleSearchApiKey;
                AdminGoogleSearchCxBox.Text = sysCfg.GoogleSearchEngineId;
                AdminPixabayKeyBox.Text = sysCfg.PixabayApiKey;
                AdminGeminiStatusText.Text = string.IsNullOrWhiteSpace(sysCfg.GeminiApiKey)
                    ? "⚠ Chưa nhập Gemini API Key trên DB."
                    : $"✅ Đã lưu trên DB · Cập nhật {sysCfg.UpdatedAtUtc.ToLocalTime():dd/MM HH:mm}";
            }
            else
            {
                AdminGeminiApiKeyBox.Text = _settings.GeminiApiKey;
                AdminGeminiModelComboBox.Text = string.IsNullOrWhiteSpace(_settings.GeminiModel)
                    ? "gemini-3-flash-preview"
                    : _settings.GeminiModel;
                AdminGoogleSearchKeyBox.Text = _settings.GoogleSearchApiKey;
                AdminGoogleSearchCxBox.Text = _settings.GoogleSearchEngineId;
                AdminPixabayKeyBox.Text = _settings.PixabayApiKey;
                AdminGeminiStatusText.Text = "⚠ Chưa có cấu hình Gemini API trên DB.";
            }
            RenderOverview();
        }
        finally
        {
            AdminProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private void RenderOverview()
    {
        if (_overview == null) return;

        AdminModeText.Text = _overview.IsMongoConnected ? "☁ Đang đọc MongoDB Atlas" : "💾 Đang đọc dữ liệu cục bộ";
        AdminModeBadge.SetResourceReference(Border.BackgroundProperty, _overview.IsMongoConnected ? "SuccessBg" : "BgGhost");
        AdminModeText.SetResourceReference(TextBlock.ForegroundProperty, _overview.IsMongoConnected ? "SuccessFg" : "TextSecondary");

        KpiUsersText.Text = _overview.Users.Count.ToString();
        KpiContentText.Text = $"{_overview.TotalDecks} / {_overview.TotalItems}";
        KpiNotesSubText.Text = $"{_overview.TotalNotes} ghi chép buổi học";

        int openTickets = _overview.Tickets.Count(t => t.Status != "Đã xử lý");
        KpiTicketsText.Text = _overview.Tickets.Count.ToString();
        KpiOpenTicketsSubText.Text = $"{openTickets} chưa xử lý";

        double kb = _overview.LocalStorageBytes / 1024.0;
        KpiStorageText.Text = kb >= 1024 ? $"{kb / 1024.0:0.##} MB" : $"{kb:0.#} KB";
        KpiBakSubText.Text = $"{_overview.BackupFileCount} file backup (.bak)";

        string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MangJP");
        AdminSystemInfoText.Text =
            $"• Phiên bản phần mềm: {_appVersion}\n" +
            $"• Tài khoản quản trị mặc định: {AuthService.BuiltInAdminUsername} (đã cấu hình trong hệ thống)\n" +
            $"• Trạng thái MongoDB: {(_overview.IsMongoConnected ? "Đã kết nối trực tuyến" : "Chưa kết nối / Chế độ cục bộ")}\n" +
            $"• Database Name: {_settings.MongoDatabaseName}\n" +
            $"• Model AI đang chọn: {_settings.GeminiModel}\n" +
            $"• Thư mục dữ liệu cục bộ: {dataDir}";

        RenderUsersList();
        RenderTicketsList();
    }

    private void OnUserSearchChanged(object sender, TextChangedEventArgs e) => RenderUsersList();

    private void RenderUsersList()
    {
        AdminUsersListPanel.Children.Clear();
        if (_overview == null) return;

        string q = AdminUserSearchBox.Text.Trim();
        var list = string.IsNullOrWhiteSpace(q)
            ? _overview.Users
            : _overview.Users.Where(u => VietnameseSearchHelper.MatchesQuery(q, u.Username, u.FullName, u.Email)).ToList();

        if (list.Count == 0)
        {
            var empty = new TextBlock { Text = "Chưa có tài khoản người dùng nào.", FontSize = 13, Margin = new Thickness(0, 12, 0, 12) };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            AdminUsersListPanel.Children.Add(empty);
            return;
        }

        foreach (var u in list)
        {
            var card = new Border
            {
                BorderThickness = new Thickness(0.75),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };
            card.SetResourceReference(Border.BackgroundProperty, "BgSubCard");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderDivider");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var info = new StackPanel();
            var titleTb = new TextBlock
            {
                Text = $"{u.Username}  ·  {u.FullName}",
                FontSize = 13.5,
                FontWeight = FontWeights.Bold
            };
            titleTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");

            var subTb = new TextBlock
            {
                Text = $"📧 {u.Email}  ·  Tạo ngày: {u.CreatedAt.ToLocalTime():dd/MM/yyyy HH:mm}",
                FontSize = 11.5,
                Margin = new Thickness(0, 2, 0, 0)
            };
            subTb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

            info.Children.Add(titleTb);
            info.Children.Add(subTb);
            Grid.SetColumn(info, 0);
            grid.Children.Add(info);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var newPwdBox = new System.Windows.Controls.TextBox
            {
                Width = 140,
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center,
                Style = (Style)FindResource("ModernTextBoxStyle"),
                Tag = "MK mới (>=6)...",
                Margin = new Thickness(0, 0, 6, 0)
            };
            var resetBtn = new Button
            {
                Content = "🔑 Đặt lại MK",
                Style = (Style)FindResource("MiniActionButtonStyle"),
                Margin = new Thickness(0, 0, 6, 0)
            };
            resetBtn.Click += async (_, _) =>
            {
                if (_adminService == null) return;
                AdminProgressBar.Visibility = Visibility.Visible;
                var res = await _adminService.ResetUserPasswordAsync(_settings, u.Id, newPwdBox.Text.Trim());
                AdminProgressBar.Visibility = Visibility.Collapsed;
                if (res.Success) newPwdBox.Text = string.Empty;
                ShowToast?.Invoke(res.Message, res.Success);
            };

            var delBtn = new Button
            {
                Content = "🗑 Xóa",
                Style = (Style)FindResource("MiniActionButtonStyle")
            };
            delBtn.Click += async (_, _) =>
            {
                if (_adminService == null) return;
                if (MessageBox.Show($"Xóa tài khoản \"{u.Username}\" khỏi hệ thống?", "Xác nhận xóa tài khoản", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;
                AdminProgressBar.Visibility = Visibility.Visible;
                var res = await _adminService.DeleteUserAsync(_settings, u.Id);
                ShowToast?.Invoke(res.Message, res.Success);
                await RefreshOverviewAsync();
            };

            actions.Children.Add(newPwdBox);
            actions.Children.Add(resetBtn);
            actions.Children.Add(delBtn);
            Grid.SetColumn(actions, 1);
            grid.Children.Add(actions);

            card.Child = grid;
            AdminUsersListPanel.Children.Add(card);
        }
    }

    private void RenderTicketsList()
    {
        AdminTicketsListPanel.Children.Clear();
        if (_overview == null) return;

        if (_overview.Tickets.Count == 0)
        {
            var empty = new TextBlock { Text = "Chưa có phản hồi hay báo lỗi nào.", FontSize = 13, Margin = new Thickness(0, 12, 0, 12) };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            AdminTicketsListPanel.Children.Add(empty);
            return;
        }

        foreach (var t in _overview.Tickets)
        {
            bool resolved = t.Status == "Đã xử lý";
            var card = new Border
            {
                BorderThickness = new Thickness(0.75),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 10)
            };
            card.SetResourceReference(Border.BackgroundProperty, "BgSubCard");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderDivider");

            var stack = new StackPanel();
            var topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleStack = new StackPanel { Orientation = Orientation.Horizontal };
            var statusPill = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            statusPill.SetResourceReference(Border.BackgroundProperty, resolved ? "SuccessBg" : "WarningBg");
            var statusText = new TextBlock { Text = resolved ? "✅ Đã xử lý" : "🟡 Mới", FontSize = 11, FontWeight = FontWeights.Bold };
            statusText.SetResourceReference(TextBlock.ForegroundProperty, resolved ? "SuccessFg" : "WarningFg");
            statusPill.Child = statusText;

            var titleTb = new TextBlock { Text = $"{t.Category} — {t.Title}", FontSize = 13.5, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            titleTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");

            titleStack.Children.Add(statusPill);
            titleStack.Children.Add(titleTb);
            Grid.SetColumn(titleStack, 0);
            topGrid.Children.Add(titleStack);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal };
            var toggleBtn = new Button
            {
                Content = resolved ? "↩ Mở lại" : "✅ Đánh dấu đã xử lý",
                Style = (Style)FindResource("MiniActionButtonStyle"),
                Margin = new Thickness(0, 0, 6, 0)
            };
            toggleBtn.Click += async (_, _) =>
            {
                if (_adminService == null) return;
                await _adminService.UpdateTicketStatusAsync(_settings, t.Id, resolved ? "Mới" : "Đã xử lý");
                await RefreshOverviewAsync();
            };
            var delBtn = new Button { Content = "🗑", Style = (Style)FindResource("MiniActionButtonStyle") };
            delBtn.Click += async (_, _) =>
            {
                if (_adminService == null) return;
                if (MessageBox.Show("Xóa phản hồi này?", "Xác nhận", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;
                await _adminService.DeleteTicketAsync(_settings, t.Id);
                await RefreshOverviewAsync();
            };
            btnRow.Children.Add(toggleBtn);
            btnRow.Children.Add(delBtn);
            Grid.SetColumn(btnRow, 1);
            topGrid.Children.Add(btnRow);

            var metaTb = new TextBlock
            {
                Text = $"Người gửi: {t.Username} ({t.Email}) · {t.CreatedAtUtc.ToLocalTime():dd/MM/yyyy HH:mm}",
                FontSize = 11.5,
                Margin = new Thickness(0, 4, 0, 6)
            };
            metaTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");

            var descTb = new TextBlock { Text = t.Description, FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
            descTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");

            stack.Children.Add(topGrid);
            stack.Children.Add(metaTb);
            stack.Children.Add(descTb);

            if (!string.IsNullOrWhiteSpace(t.Diagnostics))
            {
                var diagTb = new TextBlock
                {
                    Text = t.Diagnostics.Trim(),
                    FontSize = 11,
                    Margin = new Thickness(0, 6, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                };
                diagTb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
                stack.Children.Add(diagTb);
            }

            card.Child = stack;
            AdminTicketsListPanel.Children.Add(card);
        }
    }

    private void OnAdminSubTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tab) return;
        AdminPanelUsers.Visibility = tab == "Users" ? Visibility.Visible : Visibility.Collapsed;
        AdminPanelTickets.Visibility = tab == "Tickets" ? Visibility.Visible : Visibility.Collapsed;
        AdminPanelSystem.Visibility = tab == "System" ? Visibility.Visible : Visibility.Collapsed;

        var primary = (Style)FindResource("PrimaryButtonStyle");
        var ghost = (Style)FindResource("GhostButtonStyle");
        AdminTabUsersBtn.Style = tab == "Users" ? primary : ghost;
        AdminTabTicketsBtn.Style = tab == "Tickets" ? primary : ghost;
        AdminTabSystemBtn.Style = tab == "System" ? primary : ghost;
    }

    private async void OnAdminTestMongoClick(object sender, RoutedEventArgs e)
    {
        if (OnTestMongoRequested == null) return;
        AdminProgressBar.Visibility = Visibility.Visible;
        try
        {
            var res = await OnTestMongoRequested();
            ShowToast?.Invoke(res.Message, res.Success);
            await RefreshOverviewAsync();
        }
        finally
        {
            AdminProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private void OnAdminOpenDataFolderClick(object sender, RoutedEventArgs e)
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MangJP");
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
    }

    private void OnAdminViewLogClick(object sender, RoutedEventArgs e)
    {
        string logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MangJP", "startup.log");
        if (!File.Exists(logPath))
        {
            ShowToast?.Invoke("Chưa có file startup.log.", false);
            return;
        }
        Process.Start(new ProcessStartInfo("notepad.exe", logPath) { UseShellExecute = true });
    }

    private async void OnAdminCleanupClick(object sender, RoutedEventArgs e)
    {
        if (_adminService == null) return;
        if (MessageBox.Show("Xóa các file backup (.bak) và dọn trắng startup.log trên máy?", "Xác nhận bảo trì", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        var (count, bytes) = _adminService.CleanupBackupsAndLogs();
        ShowToast?.Invoke($"🧹 Đã dọn {count} file ({bytes / 1024.0:0.#} KB).", true);
        await RefreshOverviewAsync();
    }

    private async void OnAdminSaveMongoClick(object sender, RoutedEventArgs e)
    {
        if (_store == null) return;
        string uri = AdminMongoUriBox.Text.Trim();
        string dbName = string.IsNullOrWhiteSpace(AdminMongoDbNameBox.Text)
            ? "HocNhatCungMangJP"
            : AdminMongoDbNameBox.Text.Trim();

        if (!DatabaseStore.IsValidMongoUri(uri))
        {
            AdminMongoStatusText.Text = "❌ Connection String không hợp lệ (cần bắt đầu bằng mongodb:// hoặc mongodb+srv://).";
            ShowToast?.Invoke("MongoDB Connection String không hợp lệ.", false);
            return;
        }

        AdminSaveMongoBtn.IsEnabled = false;
        AdminProgressBar.Visibility = Visibility.Visible;
        AdminMongoStatusText.Text = "Đang kiểm tra kết nối...";
        try
        {
            var (ok, msg) = await _store.TestMongoConnectionAsync(uri, dbName);
            if (ok)
            {
                _settings.MongoConnectionString = uri;
                _settings.MongoDatabaseName = dbName;
                _store.SaveSettings(_settings);
                AdminMongoStatusText.Text = $"✅ Đã lưu & kết nối thành công ({dbName})";
                ShowToast?.Invoke($"✅ Đã lưu cấu hình Server Cơ sở dữ liệu ({dbName})!", true);
                if (OnMongoConfigSaved != null)
                    await OnMongoConfigSaved(uri, dbName);
                await RefreshOverviewAsync();
            }
            else
            {
                AdminMongoStatusText.Text = $"❌ {msg}";
                ShowToast?.Invoke("Không thể kết nối đến Server Cơ sở dữ liệu.", false);
            }
        }
        finally
        {
            AdminSaveMongoBtn.IsEnabled = true;
            AdminProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private async void OnAdminSaveGeminiClick(object sender, RoutedEventArgs e)
    {
        if (_store == null) return;
        string apiKey = AdminGeminiApiKeyBox.Text.Trim();
        string model = string.IsNullOrWhiteSpace(AdminGeminiModelComboBox.Text)
            ? "gemini-3-flash-preview"
            : AdminGeminiModelComboBox.Text.Trim();

        string gKey = AdminGoogleSearchKeyBox.Text.Trim();
        string gCx = AdminGoogleSearchCxBox.Text.Trim();
        string pKey = AdminPixabayKeyBox.Text.Trim();

        AdminSaveGeminiBtn.IsEnabled = false;
        AdminProgressBar.Visibility = Visibility.Visible;
        try
        {
            var (ok, msg) = await _store.SaveSystemAppConfigAsync(_settings, apiKey, model, AuthService.BuiltInAdminUsername, gKey, gCx, pKey);
            AdminGeminiStatusText.Text = msg;
            ShowToast?.Invoke(msg, ok);
            if (ok)
                OnSystemGeminiSaved?.Invoke(apiKey, model);
        }
        finally
        {
            AdminSaveGeminiBtn.IsEnabled = true;
            AdminProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private void OnAdminOpenSettingsClick(object sender, RoutedEventArgs e) => OnOpenSettingsRequested?.Invoke();
}
