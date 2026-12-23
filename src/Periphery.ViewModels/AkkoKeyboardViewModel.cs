using CommunityToolkit.Mvvm.ComponentModel;
using Periphery.Core.Devices;
using Periphery.Core.Keyboard;

namespace Periphery.ViewModels;

/// <summary>A Rongyuan ry5088 keyboard (the Akko 5075 V5 HE TMR) behind its dongle.</summary>
public sealed partial class AkkoKeyboardViewModel(Peripheral device, IRongyuanKeyboard keyboard, TimeProvider time) : DeviceViewModel(device, time)
{
    [ObservableProperty] public partial bool IsOnline { get; set; }
    [ObservableProperty] public partial int BatteryPercent { get; set; }
    [ObservableProperty] public partial string? Firmware { get; set; }

    protected override string LoadedSummary => IsOnline ? $"{BatteryPercent}%" : "Asleep";

    // Unlit while the keyboard is away, like the real one.
    protected override object Look => new KeyboardLook("static", IsOnline ? 0.5 : 0, 0.5, false, false, "#3B82F6");

    protected override string? Footer => Firmware is null ? null : $"Firmware {Firmware}";

    protected override IReadOnlyList<Control> Cards() => IsOnline
        ?
        [
            new BatteryControl("battery", "Battery", BatteryPercent, null) { Anchor = "kb.center" },
            new InfoControl("connection", "Connection", "2.4G dongle") { Anchor = "kb.port" },
        ]
        : [new AwayControl("power", "Keyboard", "Asleep", "Press a key, then retry") { Anchor = "kb.center" }];

    protected override async Task LoadCoreAsync() => Show(await keyboard.ReadStatusAsync());

    /// <summary>Re-reads battery and connection; a keyboard that just woke gets a full load.</summary>
    public async Task RefreshStatusAsync()
    {
        bool wasOnline = IsOnline;
        Show(await keyboard.ReadStatusAsync());
        if (IsOnline && !wasOnline) await LoadAsync();
    }

    void Show(RongyuanStatus status)
    {
        IsOnline = status.Online;
        if (status.Online)
        {
            BatteryPercent = status.Battery;
            Firmware = status.Identity is { } id ? $"{id.Firmware:X}" : null;
        }
        // The model is only known once the keyboard has answered.
        OnPropertyChanged(nameof(Name));
        Badge = status.Online ? $"{status.Battery}%" : "asleep";
    }
}
