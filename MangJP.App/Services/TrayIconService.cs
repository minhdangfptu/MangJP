using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MangJP.Core.Models;

namespace MangJP.App.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly Icon _generatedIcon;
    private readonly Action _onOpenRequested;
    private readonly Action _onReviewRequested;
    private readonly Action _onExitRequested;
    private bool _isLightTheme;

    public TrayIconService(
        Action onOpenRequested,
        Action onReviewRequested,
        Action onExitRequested,
        AppThemeMode initialTheme)
    {
        _onOpenRequested = onOpenRequested;
        _onReviewRequested = onReviewRequested;
        _onExitRequested = onExitRequested;
        _generatedIcon = CreateAppIcon();

        _menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
            Padding = new Padding(4, 6, 4, 6)
        };

        var openItem = new ToolStripMenuItem("🏠  Mở MăngJP") { AutoSize = false, Size = new Size(216, 34) };
        openItem.Click += (_, _) => _onOpenRequested();

        var reviewItem = new ToolStripMenuItem("⚡  Ôn tập từ đến hạn ngay") { AutoSize = false, Size = new Size(216, 34) };
        reviewItem.Click += (_, _) => _onReviewRequested();

        var exitItem = new ToolStripMenuItem("✕  Thoát hoàn toàn") { AutoSize = false, Size = new Size(216, 34) };
        exitItem.Click += (_, _) => _onExitRequested();

        _menu.Items.Add(openItem);
        _menu.Items.Add(reviewItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(exitItem);

        ApplyTheme(initialTheme);

        _notifyIcon = new NotifyIcon
        {
            Icon = _generatedIcon,
            Text = "MăngJP — Học tiếng Nhật thông minh",
            ContextMenuStrip = _menu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => _onOpenRequested();
        _notifyIcon.BalloonTipClicked += (_, _) => _onReviewRequested();
    }

    public void ApplyTheme(AppThemeMode mode)
    {
        _isLightTheme = ThemeManager.ResolveIsLight(mode);
        _menu.Renderer = new MangJpMenuRenderer(_isLightTheme);
        _menu.BackColor = _isLightTheme ? Color.White : Color.FromArgb(17, 24, 39);
        _menu.ForeColor = _isLightTheme ? Color.FromArgb(15, 23, 42) : Color.FromArgb(248, 250, 252);
        _menu.Invalidate();
    }

    public void ShowReviewNotification(int forgottenCount, int dueCount)
    {
        if (forgottenCount <= 0 && dueCount <= 0)
            return;

        string title = "MăngJP — Nhắc ôn tập tiếng Nhật";
        string body = (forgottenCount, dueCount) switch
        {
            (> 0, > 0) => $"Bạn có {forgottenCount} từ chưa nhớ cần học lại và {dueCount} từ đã nhớ đến hạn ôn (SRS)!",
            (> 0, 0) => $"Bạn có {forgottenCount} từ chưa nhớ cần học lại ngay!",
            _ => $"Bạn có {dueCount} từ đã nhớ đến hạn ôn tập theo lịch Spaced Repetition!"
        };

        _notifyIcon.ShowBalloonTip(6000, title, body, ToolTipIcon.None);
    }

    public void ShowCustomNotification(string title, string body)
    {
        _notifyIcon.ShowBalloonTip(7000, title, body, ToolTipIcon.None);
    }

    private static Icon CreateAppIcon()
    {
        try
        {
            var streamInfo = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/Assets/MangJP.ico"));
            if (streamInfo != null)
            {
                using var stream = streamInfo.Stream;
                return new Icon(stream);
            }
        }
        catch
        {
            // Fallback below
        }

        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(225, 29, 72));
        g.FillEllipse(bgBrush, 1, 1, 30, 30);

        using var font = new Font("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var textBrush = new SolidBrush(Color.White);
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString("JP", font, textBrush, new RectangleF(0, 1, 32, 32), sf);

        IntPtr hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _generatedIcon.Dispose();
    }

    private sealed class MangJpMenuRenderer(bool isLight) : ToolStripProfessionalRenderer(new MangJpColorTable(isLight))
    {
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var rect = new Rectangle(6, 2, e.Item.Width - 14, e.Item.Height - 4);
            if (e.Item.Selected)
            {
                Color hoverBg = isLight ? Color.FromArgb(255, 241, 242) : Color.FromArgb(76, 5, 25);
                Color hoverBorder = isLight ? Color.FromArgb(253, 164, 175) : Color.FromArgb(244, 63, 94);
                using var b = new SolidBrush(hoverBg);
                using var p = new Pen(hoverBorder, 1f);
                using var path = RoundedRect(rect, 7);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillPath(b, path);
                e.Graphics.DrawPath(p, path);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            Color fg = e.Item.Selected
                ? (isLight ? Color.FromArgb(190, 18, 60) : Color.FromArgb(253, 164, 175))
                : (isLight ? Color.FromArgb(15, 23, 42) : Color.FromArgb(248, 250, 252));

            var textRect = new Rectangle(16, 0, e.Item.Width - 28, e.Item.Height);
            TextRenderer.DrawText(
                e.Graphics,
                e.Text,
                e.Item.Font,
                textRect,
                fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            Color line = isLight ? Color.FromArgb(226, 232, 240) : Color.FromArgb(37, 48, 66);
            int y = e.Item.Height / 2;
            using var pen = new Pen(line);
            e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            Color border = isLight ? Color.FromArgb(226, 232, 240) : Color.FromArgb(37, 48, 66);
            using var pen = new Pen(border, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    private sealed class MangJpColorTable(bool isLight) : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => isLight ? Color.White : Color.FromArgb(17, 24, 39);
        public override Color MenuBorder => isLight ? Color.FromArgb(226, 232, 240) : Color.FromArgb(37, 48, 66);
        public override Color ImageMarginGradientBegin => ToolStripDropDownBackground;
        public override Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
        public override Color ImageMarginGradientEnd => ToolStripDropDownBackground;
    }
}
