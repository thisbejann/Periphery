using Periphery.App.ViewModels;
using Forms = System.Windows.Forms;

namespace Periphery.App;

/// <summary>Notification-area icon: left click toggles the flyout, right click shows the menu.</summary>
sealed class TrayIcon : IDisposable
{
    readonly Forms.NotifyIcon _icon;
    readonly Icon _image;
    string _text = "Periphery";

    public TrayIcon(MainViewModel main, Action toggleFlyout, Action exit)
    {
        _image = CreateIcon();
        var startup = new Forms.ToolStripMenuItem("Start with Windows") { Checked = StartupRegistration.IsEnabled, CheckOnClick = true };
        startup.CheckedChanged += (_, _) => StartupRegistration.SetEnabled(startup.Checked);

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Periphery", null, (_, _) => toggleFlyout());
        menu.Items.Add("Rescan devices", null, (_, _) => _ = main.RefreshCommand.ExecuteAsync(null));
        menu.Items.Add(startup);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => exit());
        // The flyout's settings can flip it too.
        menu.Opening += (_, _) => startup.Checked = StartupRegistration.IsEnabled;
        TrayMenuRenderer.Apply(menu);

        _icon = new Forms.NotifyIcon
        {
            Icon = _image,
            Text = _text,
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) toggleFlyout();
        };
        // The shell would draw the tooltip over the open menu.
        menu.Opening += (_, _) => _icon.Text = "";
        menu.Closed += (_, _) => _icon.Text = _text;
        main.TrayTextChanged += text =>
        {
            _text = text.Length > 127 ? text[..127] : text;
            if (!menu.Visible) _icon.Text = _text;
        };
    }

    /// <summary>The app logo, at the size the notification area draws (rendered from Themes/Logo.xaml by tools/make-icon.ps1).</summary>
    static Icon CreateIcon()
    {
        using var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/Periphery.ico")).Stream;
        return new Icon(stream, Forms.SystemInformation.SmallIconSize);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _image.Dispose();
    }
}
