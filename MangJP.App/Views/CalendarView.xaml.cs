using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MangJP.Core.Models;
using MangJP.Core.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using UserControl = System.Windows.Controls.UserControl;

namespace MangJP.App.Views;

public partial class CalendarView : UserControl
{
    private readonly GoogleCalendarService _gcal = new();
    private List<LessonNote> _notes = [];
    private AppSettings _settings = new();
    private DateTime _currentMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private DateTime _selectedDate = DateTime.Today;
    private LessonNote? _editingNote;

    public Action<LessonNote>? OnAddOrUpdateNoteRequested { get; set; }
    public Action<LessonNote>? OnDeleteNoteRequested { get; set; }
    public Action<LessonNote>? OnOpenNoteEditorRequested { get; set; }
    public Action? OnOpenSettingsRequested { get; set; }
    public Action<string, bool>? ShowToast { get; set; }

    public CalendarView()
    {
        InitializeComponent();
    }

    public void LoadData(List<LessonNote> notes, AppSettings settings)
    {
        _notes = notes;
        _settings = settings;
        UpdateGoogleStatus();
        RenderMonth();
        RenderDayAgenda();
    }

    private void UpdateGoogleStatus()
    {
        if (GoogleCalendarService.IsConnected(_settings))
        {
            GoogleStatusText.Text = $"✅ Google Calendar · Nhắc trước {_settings.GoogleReminderMinutes} phút";
            GoogleStatusText.SetResourceReference(TextBlock.ForegroundProperty, "AccentSoftFg");
        }
        else
        {
            GoogleStatusText.Text = "⚪ Chưa kết nối Google Calendar";
            GoogleStatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        }
    }

    private void RenderMonth()
    {
        MonthTitleText.Text = $"Tháng {_currentMonth:MM / yyyy}";
        DaysGrid.Children.Clear();

        // Monday = 0 .. Sunday = 6
        int firstOffset = ((int)_currentMonth.DayOfWeek + 6) % 7;
        DateTime gridStart = _currentMonth.AddDays(-firstOffset);

        for (int i = 0; i < 42; i++)
        {
            DateTime day = gridStart.AddDays(i);
            bool inMonth = day.Month == _currentMonth.Month;
            bool isToday = day.Date == DateTime.Today;
            bool isSelected = day.Date == _selectedDate.Date;

            var dayNotes = _notes.Where(n => n.StudyDate.Date == day.Date).ToList();

            var cell = new Border
            {
                CornerRadius = new CornerRadius(10),
                Margin = new Thickness(3),
                Padding = new Thickness(7, 5, 7, 5),
                BorderThickness = new Thickness(isSelected ? 1.25 : 0.75),
                Cursor = System.Windows.Input.Cursors.Hand,
                Opacity = inMonth ? 1.0 : 0.42
            };
            cell.SetResourceReference(BackgroundProperty, isSelected ? "AccentSoftBg" : "BgSubCard");
            cell.SetResourceReference(BorderBrushProperty, isSelected ? "AccentPrimary" : (isToday ? "WarningFg" : "BorderDivider"));

            cell.MouseLeftButtonUp += (_, _) =>
            {
                _selectedDate = day.Date;
                RenderMonth();
                RenderDayAgenda();
            };

            var stack = new StackPanel();
            var top = new Grid();
            var numText = new TextBlock
            {
                Text = day.Day.ToString(),
                FontSize = 12,
                FontWeight = isToday || isSelected ? FontWeights.Bold : FontWeights.SemiBold
            };
            numText.SetResourceReference(TextBlock.ForegroundProperty, isToday ? "AccentPrimary" : "TextPrimary");
            top.Children.Add(numText);

            if (dayNotes.Count > 0)
            {
                var countBadge = new TextBlock
                {
                    Text = $"{dayNotes.Count} buổi",
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                countBadge.SetResourceReference(TextBlock.ForegroundProperty, "AccentSoftFg");
                top.Children.Add(countBadge);
            }
            stack.Children.Add(top);

            foreach (var note in dayNotes.Take(2))
            {
                var pill = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(5, 2, 5, 2),
                    Margin = new Thickness(0, 3, 0, 0)
                };
                pill.SetResourceReference(BackgroundProperty, "BgCard");
                pill.Child = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(note.StudyTime) ? note.Title : $"{note.StudyTime} · {note.Title}",
                    FontSize = 10,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                ((TextBlock)pill.Child).SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
                stack.Children.Add(pill);
            }

            if (dayNotes.Count > 2)
            {
                var more = new TextBlock
                {
                    Text = $"+{dayNotes.Count - 2} buổi nữa",
                    FontSize = 9.5,
                    Margin = new Thickness(2, 2, 0, 0)
                };
                more.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
                stack.Children.Add(more);
            }

            cell.Child = stack;
            DaysGrid.Children.Add(cell);
        }
    }

    private void RenderDayAgenda()
    {
        SelectedDayTitle.Text = $"📅 Ngày {_selectedDate:dd/MM/yyyy}";
        var dayNotes = _notes
            .Where(n => n.StudyDate.Date == _selectedDate.Date)
            .OrderBy(n => n.StudyTime)
            .ToList();

        SelectedDaySub.Text = $"{dayNotes.Count} buổi học trong ngày";
        DayEventsPanel.Children.Clear();

        if (dayNotes.Count == 0)
        {
            DayEventsPanel.Children.Add(new TextBlock
            {
                Text = "Không có buổi học nào trong ngày này.\nBạn có thể thêm nhanh ở khung bên dưới!",
                FontSize = 12.5,
                Foreground = (Brush)FindResource("TextMuted"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 14, 2, 0)
            });
            return;
        }

        foreach (var note in dayNotes)
        {
            var card = new Border
            {
                Background = (Brush)FindResource("BgSubCard"),
                BorderBrush = (Brush)FindResource("BorderDivider"),
                BorderThickness = new Thickness(0.75),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var stack = new StackPanel();
            var header = new Grid();
            header.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(note.Title) ? "(Chưa đặt tên)" : note.Title,
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("TextPrimary"),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            header.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(note.GoogleEventId) ? "⚪ Chưa đồng bộ" : "☁ Đã lên Google",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource(string.IsNullOrWhiteSpace(note.GoogleEventId) ? "TextMuted" : "AccentSoftFg"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            });
            stack.Children.Add(header);

            if (!string.IsNullOrWhiteSpace(note.StudyTime))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"🕒 {note.StudyTime}  ·  🔔 Nhắc trước {_settings.GoogleReminderMinutes} phút",
                    FontSize = 11.5,
                    Foreground = (Brush)FindResource("TextSecondary"),
                    Margin = new Thickness(0, 4, 0, 0)
                });
            }

            if (!string.IsNullOrWhiteSpace(note.PreparationMaterials))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"📚 Tài liệu: {note.PreparationMaterials}",
                    FontSize = 11.5,
                    Foreground = (Brush)FindResource("TextSecondary"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0)
                });
            }

            var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var openBtn = new Button
            {
                Content = "📓 Mở ghi chép",
                Style = (Style)FindResource("MiniActionButtonStyle"),
                Margin = new Thickness(0, 0, 6, 4)
            };
            openBtn.Click += (_, _) => OnOpenNoteEditorRequested?.Invoke(note);
            actions.Children.Add(openBtn);

            var editBtn = new Button
            {
                Content = "✏ Sửa",
                Style = (Style)FindResource("MiniActionButtonStyle"),
                Margin = new Thickness(0, 0, 6, 4)
            };
            editBtn.Click += (_, _) => BeginEditSession(note);
            actions.Children.Add(editBtn);

            var syncBtn = new Button
            {
                Content = string.IsNullOrWhiteSpace(note.GoogleEventId) ? "☁ Đẩy Google" : "🔄 Cập nhật Google",
                Style = (Style)FindResource("MiniActionButtonStyle"),
                Margin = new Thickness(0, 0, 6, 4)
            };
            syncBtn.Click += async (_, _) => await SyncSingleNoteAsync(note);
            actions.Children.Add(syncBtn);

            var delBtn = new Button
            {
                Content = "🗑",
                Style = (Style)FindResource("MiniActionButtonStyle"),
                Margin = new Thickness(0, 0, 0, 4),
                ToolTip = "Xóa buổi học"
            };
            delBtn.Click += (_, _) => DeleteSession(note);
            actions.Children.Add(delBtn);

            stack.Children.Add(actions);
            card.Child = stack;
            DayEventsPanel.Children.Add(card);
        }
    }

    private async Task SyncSingleNoteAsync(LessonNote note)
    {
        CalendarProgressBar.IsIndeterminate = true;
        CalendarProgressBar.Visibility = Visibility.Visible;
        try
        {
            var result = await _gcal.UpsertLessonEventAsync(_settings, note);
            if (result.Success && !string.IsNullOrWhiteSpace(result.EventId))
            {
                note.GoogleEventId = result.EventId;
                OnAddOrUpdateNoteRequested?.Invoke(note);
                RenderDayAgenda();
            }
            ShowToast?.Invoke(result.Message, result.Success);
        }
        finally
        {
            CalendarProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private async void OnSyncAllClick(object sender, RoutedEventArgs e)
    {
        if (!GoogleCalendarService.IsConnected(_settings))
        {
            ShowToast?.Invoke("Chưa kết nối Google Calendar. Hãy cấu hình trong tab Cài đặt.", false);
            return;
        }

        var upcoming = _notes.Where(n => n.StudyDate.Date >= DateTime.Today).ToList();
        if (upcoming.Count == 0)
        {
            ShowToast?.Invoke("Không có buổi học sắp tới nào để đồng bộ.", false);
            return;
        }

        SyncAllBtn.IsEnabled = false;
        CalendarProgressBar.IsIndeterminate = false;
        CalendarProgressBar.Minimum = 0;
        CalendarProgressBar.Maximum = upcoming.Count;
        CalendarProgressBar.Value = 0;
        CalendarProgressBar.Visibility = Visibility.Visible;
        int okCount = 0;
        int done = 0;
        try
        {
            foreach (var note in upcoming)
            {
                var res = await _gcal.UpsertLessonEventAsync(_settings, note);
                if (res.Success && !string.IsNullOrWhiteSpace(res.EventId))
                {
                    note.GoogleEventId = res.EventId;
                    OnAddOrUpdateNoteRequested?.Invoke(note);
                    okCount++;
                }
                done++;
                CalendarProgressBar.Value = done;
            }
            RenderDayAgenda();
            ShowToast?.Invoke($"✅ Đã đồng bộ {okCount}/{upcoming.Count} buổi học lên Google Calendar!", okCount > 0);
        }
        finally
        {
            CalendarProgressBar.Visibility = Visibility.Collapsed;
            CalendarProgressBar.IsIndeterminate = true;
            SyncAllBtn.IsEnabled = true;
        }
    }

    private void BeginEditSession(LessonNote note)
    {
        _editingNote = note;
        QuickFormTitle.Text = "✏ CHỈNH SỬA BUỔI HỌC";
        QuickTitleBox.Text = note.Title;
        QuickTimeBox.Text = note.StudyTime;
        QuickPrepBox.Text = note.PreparationMaterials;
        QuickSaveBtn.Content = "💾 Cập nhật buổi học";
        CancelEditBtn.Visibility = Visibility.Visible;
        QuickTitleBox.Focus();
    }

    private void OnCancelEditClick(object sender, RoutedEventArgs e)
    {
        ResetQuickForm();
    }

    private void ResetQuickForm()
    {
        _editingNote = null;
        QuickFormTitle.Text = "+ THÊM BUỔI HỌC MỚI VÀO LỊCH";
        QuickSaveBtn.Content = "📅 Lưu buổi học & Đồng bộ Google";
        CancelEditBtn.Visibility = Visibility.Collapsed;
        QuickTitleBox.Clear();
        QuickTimeBox.Clear();
        QuickPrepBox.Clear();
    }

    private void DeleteSession(LessonNote note)
    {
        string title = string.IsNullOrWhiteSpace(note.Title) ? "(Chưa đặt tên)" : note.Title;
        if (!ConfirmDialog.Show(Window.GetWindow(this), "🗑 Xóa buổi học", $"Bạn có chắc muốn xóa buổi học \"{title}\"?", "Xóa"))
            return;

        if (_editingNote?.Id == note.Id)
            ResetQuickForm();

        OnDeleteNoteRequested?.Invoke(note);
        ShowToast?.Invoke("Đã xóa buổi học khỏi lịch.", true);
    }

    private async void OnQuickAddSessionClick(object sender, RoutedEventArgs e)
    {
        if (!QuickSaveBtn.IsEnabled) return;
        QuickSaveBtn.IsEnabled = false;
        CalendarProgressBar.IsIndeterminate = true;
        CalendarProgressBar.Visibility = Visibility.Visible;
        try
        {
            string title = string.IsNullOrWhiteSpace(QuickTitleBox.Text)
                ? $"Buổi học {_selectedDate:dd/MM/yyyy}"
                : QuickTitleBox.Text.Trim();

            var note = _editingNote ?? new LessonNote { StudyDate = _selectedDate.Date };
            note.Title = title;
            note.StudyTime = string.IsNullOrWhiteSpace(QuickTimeBox.Text) ? "19:30 - 21:00" : QuickTimeBox.Text.Trim();
            note.PreparationMaterials = QuickPrepBox.Text.Trim();
            note.UpdatedAt = DateTime.Now;

            bool wasEdit = _editingNote != null;

            if (_settings.GoogleCalendarAutoSync && GoogleCalendarService.IsConnected(_settings))
            {
                var res = await _gcal.UpsertLessonEventAsync(_settings, note);
                if (res.Success && !string.IsNullOrWhiteSpace(res.EventId))
                {
                    note.GoogleEventId = res.EventId;
                    ShowToast?.Invoke($"✅ Đã {(wasEdit ? "cập nhật" : "thêm")} lịch & đồng bộ Google Calendar (nhắc trước {_settings.GoogleReminderMinutes}p)!", true);
                }
                else
                {
                    ShowToast?.Invoke($"Đã lưu lịch nội bộ. Google Calendar: {res.Message}", false);
                }
            }
            else
            {
                ShowToast?.Invoke(wasEdit ? "✅ Đã cập nhật buổi học!" : "✅ Đã thêm buổi học mới vào Lịch!", true);
            }

            OnAddOrUpdateNoteRequested?.Invoke(note);
            ResetQuickForm();
        }
        finally
        {
            CalendarProgressBar.Visibility = Visibility.Collapsed;
            QuickSaveBtn.IsEnabled = true;
        }
    }

    private void OnPrevMonthClick(object sender, RoutedEventArgs e)
    {
        _currentMonth = _currentMonth.AddMonths(-1);
        RenderMonth();
    }

    private void OnNextMonthClick(object sender, RoutedEventArgs e)
    {
        _currentMonth = _currentMonth.AddMonths(1);
        RenderMonth();
    }

    private void OnTodayClick(object sender, RoutedEventArgs e)
    {
        _currentMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        _selectedDate = DateTime.Today;
        RenderMonth();
        RenderDayAgenda();
    }

    private void OnOpenSettingsClick(object sender, RoutedEventArgs e) => OnOpenSettingsRequested?.Invoke();
}
