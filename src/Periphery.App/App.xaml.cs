using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Threading;
using Periphery.App.ViewModels;
using Periphery.Core;

namespace Periphery.App;

[SuppressMessage("Design", "CA1001", Justification = "WPF never disposes Application; ExitApp and OnExit release the owned handles.")]
public partial class App : Application
{
    const string InstanceName = "Periphery.SingleInstance";
    const string ShowSignalName = "Periphery.ShowFlyout";

    Mutex? _instanceMutex;
    EventWaitHandle? _showSignal;
    DeviceManager? _devices;
    TrayIcon? _tray;
    FlyoutWindow? _flyout;

    protected override void OnStartup(StartupEventArgs e)
    {
        _instanceMutex = new Mutex(true, InstanceName, out bool isFirst);
        if (!isFirst)
        {
            // Another copy is running: ask it to open its flyout instead.
            if (EventWaitHandle.TryOpenExisting(ShowSignalName, out var signal)) signal.Set();
            Shutdown();
            return;
        }

        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;
        Log.Info("Periphery starting");

        _devices = new DeviceManager();
        var main = new MainViewModel(_devices, new DispatcherTimeProvider(Dispatcher), new DispatcherSynchronizationContext(Dispatcher));
        _flyout = new FlyoutWindow(main);
        _tray = new TrayIcon(main, ToggleFlyout, ExitApp);

        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalName);
        new Thread(() =>
        {
            while (_showSignal.WaitOne()) Dispatcher.BeginInvoke(() => _flyout?.ShowFlyout());
        }) { IsBackground = true, Name = "ShowSignal" }.Start();

        _ = main.InitializeAsync();
        if (!e.Args.Contains("--background")) _flyout.ShowFlyout();
    }

    void ToggleFlyout()
    {
        if (_flyout is null) return;
        if (_flyout.IsVisible) _flyout.HideFlyout();
        else if (!_flyout.JustHidden) _flyout.ShowFlyout();
    }

    void ExitApp()
    {
        _tray?.Dispose();
        _devices?.Dispose();
        Shutdown();
    }

    void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled UI exception", e.Exception);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
