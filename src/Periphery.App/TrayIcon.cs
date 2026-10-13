using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Periphery.App.ViewModels;
using Forms = System.Windows.Forms;

namespace Periphery.App;

/// <summary>Notification-area icon: left click toggles the flyout, right click shows the menu.</summary>
sealed class TrayIcon : IDisposable
{
    readonly Forms.NotifyIcon _icon;
    readonly Icon _image;
    readonly MainViewModel _main;

    public TrayIcon(MainViewModel main, Action toggleFlyout, Action exit)
    {
        _main = main;
        _image = CreateIcon();
        var startup = new Forms.ToolStripMenuItem("Start with Windows") { Checked = StartupRegistration.IsEnabled, CheckOnClick = true };
        startup.CheckedChanged += (_, _) => StartupRegistration.SetEnabled(startup.Checked);

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Periphery", null, (_, _) => toggleFlyout());
        menu.Items.Add("Rescan devices", null, (_, _) => _ = main.RefreshCommand.ExecuteAsync(null));
        menu.Items.Add(startup);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => exit());

        _icon = new Forms.NotifyIcon
        {
            Icon = _image,
            Text = "Periphery",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) toggleFlyout();
        };
        main.TrayTextChanged += text => _icon.Text = text.Length > 127 ? text[..127] : text;
    }

    static Icon CreateIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var accent = new SolidBrush(Color.FromArgb(76, 194, 255));
            using var path = RoundedRect(new RectangleF(1, 1, 30, 30), 8);
            g.FillPath(accent, path);
            using var font = new Font(FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets", 15f, GraphicsUnit.Pixel);
            using var ink = new SolidBrush(Color.FromArgb(20, 20, 20));
            var glyph = ""; // mouse
            var size = g.MeasureString(glyph, font);
            g.DrawString(glyph, font, ink, (32 - size.Width) / 2 + 1, (32 - size.Height) / 2 + 1);
        }
        var handle = bitmap.GetHicon();
        var icon = (Icon)Icon.FromHandle(handle).Clone();
        DestroyIcon(handle);
        return icon;
    }

    static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _image.Dispose();
    }
}
