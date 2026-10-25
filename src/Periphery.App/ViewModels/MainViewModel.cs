using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Periphery.Core;
using Periphery.Core.Devices;
using Periphery.Core.Headset;
using Periphery.Core.Keyboard;
using Periphery.Core.Mouse;

namespace Periphery.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    readonly DeviceManager _manager;
    readonly Dispatcher _dispatcher;
    readonly DispatcherTimer _batteryTimer;

    public MainViewModel(DeviceManager manager, Dispatcher dispatcher)
    {
        _manager = manager;
        _dispatcher = dispatcher;
        _manager.DevicesChanged += (_, _) => _dispatcher.BeginInvoke(Sync);
        _batteryTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        _batteryTimer.Tick += async (_, _) => await RefreshBatteryBadgesAsync();
        _batteryTimer.Start();
    }

    public ObservableCollection<DeviceViewModel> Devices { get; } = [];

    [ObservableProperty] public partial DeviceViewModel? Selected { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))] public partial bool IsScanning { get; set; }

    public bool HasDevices => Devices.Count > 0;

    /// <summary>Line under the app name, e.g. "3 devices connected".</summary>
    public string Summary => IsScanning && Devices.Count == 0 ? "Looking for devices…"
        : Devices.Count switch { 0 => "No devices", 1 => "1 device connected", var n => $"{n} devices connected" };

    /// <summary>Raised with the text the tray tooltip should show.</summary>
    public event Action<string>? TrayTextChanged;

    public async Task InitializeAsync()
    {
        await RefreshAsync();
    }

    [RelayCommand]
    async Task RefreshAsync()
    {
        IsScanning = true;
        try
        {
            await Task.Run(_manager.RescanAsync);
            Sync();
            if (Selected is not null) await Selected.LoadAsync();
            await RefreshBatteryBadgesAsync();
        }
        finally
        {
            IsScanning = false;
        }
    }

    /// <summary>Called when the flyout opens: reload the visible device so values are fresh.</summary>
    public async Task OnShownAsync()
    {
        if (Selected is { IsBusy: false } selected) await selected.LoadAsync();
    }

    partial void OnSelectedChanged(DeviceViewModel? value)
    {
        if (value is { IsLoaded: false }) _ = value.LoadAsync();
    }

    void Sync()
    {
        var current = _manager.Devices;
        foreach (var gone in Devices.Where(vm => current.All(d => d.Id != vm.Id)).ToList())
            Devices.Remove(gone);

        for (int i = 0; i < current.Count; i++)
        {
            var existing = Devices.FirstOrDefault(vm => vm.Id == current[i].Id);
            if (existing is null)
            {
                existing = Create(current[i]);
                existing.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(DeviceViewModel.Badge)) UpdateTrayText();
                };
                Devices.Insert(Math.Min(i, Devices.Count), existing);
                if (existing is not UnsupportedViewModel) _ = existing.LoadAsync();
            }
            else if (Devices.IndexOf(existing) != i)
            {
                Devices.Move(Devices.IndexOf(existing), Math.Min(i, Devices.Count - 1));
            }
        }

        if (Selected is null || !Devices.Contains(Selected)) Selected = Devices.FirstOrDefault();
        OnPropertyChanged(nameof(HasDevices));
        OnPropertyChanged(nameof(Summary));
        UpdateTrayText();
    }

    static DeviceViewModel Create(Peripheral device) => device switch
    {
        CompxMouse m => new MouseViewModel(m, m),
        EvisionKeyboard k => new KeyboardViewModel(k, k),
        AudioHeadset h => new HeadsetViewModel(h),
        _ => new UnsupportedViewModel(device),
    };

    async Task RefreshBatteryBadgesAsync()
    {
        foreach (var mouse in Devices.OfType<MouseViewModel>())
        {
            if (mouse.Device is not ICompxMouse device || mouse.IsBusy) continue;
            try
            {
                if (await device.IsOnlineAsync() && await device.ReadBatteryAsync() is { } battery)
                {
                    mouse.BatteryPercent = battery.Percent;
                    mouse.Charging = battery.Charging;
                    mouse.Badge = $"{battery.Percent}%";
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"Battery refresh failed: {ex.Message}");
            }
        }
        foreach (var headset in Devices.OfType<HeadsetViewModel>())
        {
            if (!headset.HasBattery || headset.IsBusy) continue;
            try
            {
                await headset.RefreshBatteryAsync();
            }
            catch (Exception ex)
            {
                Log.Warn($"Headset battery refresh failed: {ex.Message}");
            }
        }
        UpdateTrayText();
    }

    void UpdateTrayText()
    {
        var parts = Devices.Where(d => d is not UnsupportedViewModel)
            .Select(d => d.Badge is { } badge ? $"{d.Name}: {badge}" : d.Name);
        TrayTextChanged?.Invoke(Devices.Count == 0 ? "Periphery — no devices" : "Periphery\n" + string.Join("\n", parts));
    }
}
