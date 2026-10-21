using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Periphery.App.ViewModels;
using Periphery.Core;

namespace Periphery.App;

/// <summary>
/// Borderless panel anchored above the notification area; hides when it loses focus. Its content is the
/// page in Web/ (the 3D desk and every device panel) in WebView2, talking to the view models through
/// <see cref="FlyoutBridge"/>. The page loads at startup and stays loaded while hidden, so opening is
/// instant; hidden, the page gets no animation frames and draws nothing, and a few seconds later WebView2
/// is suspended so Windows can reclaim its memory.
/// </summary>
public partial class FlyoutWindow : Window
{
    const string Host = "periphery.example";
    const string Origin = $"https://{Host}/";
    const int Gap = 12;

    readonly MainViewModel _main;
    readonly FlyoutBridge _bridge;
    readonly DispatcherTimer _suspend = new() { Interval = TimeSpan.FromSeconds(5) };
    long _hiddenAt;
    bool _warming;

    public FlyoutWindow(MainViewModel main)
    {
        InitializeComponent();
        _main = main;
        _bridge = new FlyoutBridge(main, Post, HideFlyout);
        Web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x0C, 0x13, 0x22);
        SourceInitialized += (_, _) => UseRoundCorners();
        _suspend.Tick += (_, _) => Suspend();
        // WebView2 only starts once its window is on screen, so show the panel off-screen while it starts;
        // the page then loads now instead of on the first open.
        _warming = true;
        Left = -32000;
        Show();
        _ = InitializeWebAsync();
    }

    async Task InitializeWebAsync()
    {
        try
        {
            var dataDir = Path.Combine(Path.GetDirectoryName(Log.LogFilePath)!, "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: dataDir);
            await Web.EnsureCoreWebView2Async(environment);
            var core = Web.CoreWebView2;

            var settings = core.Settings;
            settings.AreHostObjectsAllowed = false;
            settings.AreDefaultScriptDialogsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.IsPinchZoomEnabled = false;
            settings.IsSwipeNavigationEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
#if !DEBUG
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;
#endif

            core.SetVirtualHostNameToFolderMapping(Host, Path.Combine(AppContext.BaseDirectory, "Web"), CoreWebView2HostResourceAccessKind.Deny);
            core.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith(Origin, StringComparison.Ordinal);
            core.FrameNavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith(Origin, StringComparison.Ordinal);
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.WebMessageReceived += (_, e) =>
            {
                if (e.Source.StartsWith(Origin, StringComparison.Ordinal)) _bridge.Receive(e.WebMessageAsJson);
            };
            core.ProcessFailed += (_, e) =>
            {
                Log.Warn($"WebView2 {e.ProcessFailedKind}: {e.Reason}");
                if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
                    core.Reload();
            };
            core.Navigate(Origin + "index.html");
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowFallback("Periphery needs the Microsoft Edge WebView2 Runtime. Install it from microsoft.com/edge/webview2, then restart Periphery.");
        }
        catch (Exception ex)
        {
            Log.Error("WebView2 failed to start", ex);
            ShowFallback($"The flyout couldn't start: {ex.Message}");
        }
        if (_warming) HideFlyout();
        _warming = false;
    }

    void ShowFallback(string message)
    {
        Web.Visibility = Visibility.Collapsed;
        Fallback.Text = message;
        Fallback.Visibility = Visibility.Visible;
    }

    /// <summary>A suspended page can't take messages; it gets a fresh snapshot when the flyout opens.</summary>
    void Post(string json)
    {
        if (Web.CoreWebView2 is { IsSuspended: false } core) core.PostWebMessageAsJson(json);
    }

    async void Suspend()
    {
        _suspend.Stop();
        if (IsVisible || Web.CoreWebView2 is not { IsSuspended: false } core) return;
        try
        {
            await core.TrySuspendAsync();
        }
        catch (Exception ex)
        {
            Log.Warn($"WebView2 suspend failed: {ex.Message}");
        }
    }

    /// <summary>True right after a focus-loss hide, so the tray click that caused it doesn't reopen us.</summary>
    public bool JustHidden => Environment.TickCount64 - _hiddenAt < 300;

    public void ShowFlyout()
    {
        var area = SystemParameters.WorkArea;
        Height = Math.Min(700, area.Height - 2 * Gap);
        Left = area.Right - Width - Gap;
        Top = area.Bottom - Height - Gap;

        _warming = false;
        _suspend.Stop();
        Show();
        Activate();
        Web.Focus();
        _bridge.Schedule();
        _ = _main.OnShownAsync();
    }

    /// <summary>Hides instantly: exits should be faster than entrances, and this one is often a click elsewhere.</summary>
    public void HideFlyout()
    {
        _hiddenAt = Environment.TickCount64;
        Hide();
        _suspend.Start();
    }

    /// <summary>Alt+F4 would close the window for good; the tray reuses it, so hide instead.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (Application.Current?.Dispatcher.HasShutdownStarted == true) return;
        e.Cancel = true;
        HideFlyout();
    }

    void OnDeactivated(object? sender, EventArgs e) => HideFlyout();

    /// <summary>Windows 11 rounds the corners and draws the border; WebView2 can't sit in a transparent window.</summary>
    void UseRoundCorners()
    {
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2;
        int round = DWMWCP_ROUND;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
