using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Periphery.App.ViewModels;
using Periphery.Core;

namespace Periphery.Avalonia;

public partial class App : Application
{
    DeviceManager? _devices;
    FlyoutWindow? _flyout;
    TrayIcon? _tray;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        var desktop = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        Log.Info("Periphery.Avalonia starting");

        _devices = new DeviceManager();
        var main = new MainViewModel(_devices);
        _flyout = new FlyoutWindow(main);
        _tray = CreateTray(main);

        _ = main.InitializeAsync();
        if (!(desktop.Args ?? []).Contains("--background")) _flyout.ShowFlyout();
        base.OnFrameworkInitializationCompleted();
    }

    TrayIcon CreateTray(MainViewModel main)
    {
        var menu = new NativeMenu
        {
            Item("Open Periphery", ToggleFlyout),
            Item("Rescan devices", () => _ = main.RefreshCommand.ExecuteAsync(null)),
            new NativeMenuItemSeparator(),
            Item("Exit", Exit),
        };
        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Periphery.Avalonia/Assets/Periphery.ico"))),
            ToolTipText = "Periphery (Avalonia)",
            Menu = menu,
            IsVisible = true,
        };
        tray.Clicked += (_, _) => ToggleFlyout();
        main.TrayTextChanged += text => tray.ToolTipText = text.Length > 127 ? text[..127] : text;
        TrayIcon.SetIcons(this, [tray]);
        return tray;

        static NativeMenuItem Item(string header, Action onClick)
        {
            var item = new NativeMenuItem(header);
            item.Click += (_, _) => onClick();
            return item;
        }
    }

    void ToggleFlyout()
    {
        if (_flyout is null) return;
        if (_flyout.IsVisible) _flyout.HideFlyout();
        else if (!_flyout.JustHidden) _flyout.ShowFlyout();
    }

    void Exit()
    {
        _tray?.Dispose();
        _devices?.Dispose();
        ((IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!).Shutdown();
    }
}
