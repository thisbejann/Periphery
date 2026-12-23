using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Periphery.Core;
using Periphery.Core.Devices;
using Periphery.Core.Keyboard;

namespace Periphery.ViewModels;

/// <summary>A Rongyuan ry5088 keyboard (the Akko 5075 V5 HE TMR) behind its dongle.</summary>
public sealed partial class AkkoKeyboardViewModel(Peripheral device, IRongyuanKeyboard keyboard, TimeProvider time) : DeviceViewModel(device, time)
{
    [ObservableProperty] public partial bool IsOnline { get; set; }
    [ObservableProperty] public partial int BatteryPercent { get; set; }
    [ObservableProperty] public partial string? Firmware { get; set; }
    /// <summary>The lighting block as shown. Null until the keyboard has been read once.</summary>
    [ObservableProperty] public partial Ry5088Lighting? Lighting { get; set; }

    /// <summary>Null when the keyboard reports a rate Periphery doesn't know.</summary>
    [ObservableProperty] public partial int? PollingHz { get; set; }
    /// <summary>All four times, because a write sends them all. The flyout changes only the 2.4G one. Null when the last read timed out.</summary>
    [ObservableProperty] public partial Ry5088Sleep? Sleep { get; set; }

    static readonly int[] SleepSeconds = [60, 120, 180, 300, 600, 900, 1200, 1800, 3600];

    static Ry5088Effect? Offered(byte effect) => Ry5088Protocol.OfferedEffects.FirstOrDefault(e => e.Id == effect);

    /// <summary>The look the 3D keys simulate for each effect. Effects not listed show the colour steadily.</summary>
    static readonly Dictionary<byte, string> Patterns = new()
    {
        [0] = "off", [2] = "breathe", [4] = "wave", [5] = "ripple", [6] = "snow", [7] = "scan", [8] = "snow", [9] = "ripple",
        [10] = "wave", [11] = "ripple", [12] = "wave", [14] = "scan", [15] = "ripple", [16] = "snow", [17] = "rain", [18] = "rain",
        [20] = "bars", [22] = "bars", [23] = "scan", [24] = "snow",
    };

    const byte Neon = 3;

    bool IsRainbow => Lighting?.ColorMode == Ry5088Lighting.Rainbow;

    // Unlit while the keyboard is away, like the real one. Neon always cycles through every colour.
    protected override object Look => IsOnline && Lighting is { } l
        ? new KeyboardLook(Patterns.GetValueOrDefault(l.Effect, "static"), Level(l.Brightness), Level(l.Speed), IsRainbow || l.Effect == Neon, false, l.ColorHex)
        : new KeyboardLook("off", 0, 0, false, false, "#000000");

    static double Level(int value) => (double)value / Ry5088Protocol.MaxLevel;

    protected override string LoadedSummary => !IsOnline ? "Asleep"
        : Lighting is { } l ? $"{BatteryPercent}% · {(IsRainbow && Offered(l.Effect)?.HasColor == true ? "Rainbow " : "")}{l.EffectName}"
        : $"{BatteryPercent}%";

    protected override string? Footer => Firmware is null ? null : $"Firmware {Firmware}";

    protected override bool HasPanel => IsOnline && Lighting is not null;

    protected override IReadOnlyList<Control> Cards() => IsOnline
        ? [new BatteryControl("battery", "Battery", BatteryPercent, null) { Anchor = "kb.port" }, .. LightingControls(), .. PowerControls()]
        : [new AwayControl("power", "Keyboard", "Asleep", "Press a key, then retry") { Anchor = "kb.center" }];

    protected override IReadOnlyList<ControlSection> Sections() => HasPanel ? [new("Lighting", LightingControls()), new("Keyboard", PowerControls())] : [];

    /// <summary>Only what the current effect uses: Neon has no colour, Always on has no speed.</summary>
    List<Control> LightingControls()
    {
        if (Lighting is not { } l) return [];
        var effect = Offered(l.Effect);
        List<Control> controls =
        [
            new ChoiceControl("effect", "Effect", (int)l.Effect, EffectChoices(l.Effect)) { Anchor = "kb.space" },
            new RangeControl("brightness", "Brightness", l.Brightness, 0, Ry5088Protocol.MaxLevel) { Stepper = true, Anchor = "kb.esc" },
        ];
        if (effect?.HasSpeed == true) controls.Add(new RangeControl("speed", "Speed", l.Speed, 0, Ry5088Protocol.MaxLevel) { Anchor = "kb.arrows" });
        if (effect?.HasColor == true)
        {
            controls.Add(new ToggleControl("rainbow", "Rainbow colors", IsRainbow) { Anchor = "kb.edge" });
            controls.Add(new ColourControl("color", "Colour", l.ColorHex, KeyboardViewModel.DefaultSwatches, !IsRainbow) { Anchor = "kb.center" });
        }
        return controls;
    }

    List<Control> PowerControls()
    {
        List<Control> controls =
        [
            new ChoiceControl("polling", "Polling rate", PollingHz, [.. Ry5088Protocol.PollingHz.Order().Select(hz => new ChoiceOption(hz, $"{hz} Hz"))]) { Anchor = "kb.port" },
        ];
        if (Sleep is { } sleep)
        {
            var seconds = SleepSeconds.Append(sleep.WirelessSleep).Distinct().Order();
            controls.Add(new ChoiceControl("sleep", "Sleep after", sleep.WirelessSleep, [.. seconds.Select(s => new ChoiceOption(s, Duration(s)))]) { Anchor = "kb.edge" });
        }
        return controls;
    }

    static string Duration(int seconds) => seconds switch
    {
        60 => "1 minute",
        _ when seconds % 60 == 0 => $"{seconds / 60} minutes",
        _ => $"{seconds} seconds",
    };

    /// <summary>The offered effects, plus the current one when Akko Cloud set one that isn't offered here.</summary>
    static ChoiceOption[] EffectChoices(byte current) =>
    [
        .. Ry5088Protocol.OfferedEffects.Select(e => new ChoiceOption((int)e.Id, e.Name)),
        .. Offered(current) is null && current < Ry5088Protocol.EffectNames.Length
            ? [new ChoiceOption((int)current, $"{Ry5088Protocol.EffectNames[current]} (set in Akko Cloud)")]
            : Array.Empty<ChoiceOption>(),
    ];

    protected override void SetCore(string key, JsonElement value)
    {
        switch (key)
        {
            case "effect":
                int id = value.GetInt32();
                if (id == Lighting?.Effect) break;
                var effect = OneOf(Ry5088Protocol.OfferedEffects, Ry5088Protocol.OfferedEffects.FirstOrDefault(e => e.Id == id)!);
                Change("lighting effect", l => l.WithEffect(effect), (l, old) => l with { Effect = old.Effect, Option = old.Option });
                break;
            case "brightness":
                int brightness = Math.Clamp(value.GetInt32(), 0, Ry5088Protocol.MaxLevel);
                Change("brightness", l => l with { Brightness = brightness }, (l, old) => l with { Brightness = old.Brightness }, debounce: true);
                break;
            case "speed":
                int speed = Math.Clamp(value.GetInt32(), 0, Ry5088Protocol.MaxLevel);
                Change("speed", l => l with { Speed = speed }, (l, old) => l with { Speed = old.Speed }, debounce: true);
                break;
            case "rainbow":
                bool rainbow = value.GetBoolean();
                Change("rainbow mode", l => l with { ColorMode = rainbow ? Ry5088Lighting.Rainbow : Ry5088Lighting.FixedColor }, RestoreColor);
                break;
            case "color":
                var rgb = KeyboardViewModel.TryParseColor(value.GetString()) ?? throw new FormatException("not a #RRGGBB colour");
                Change("color", l => l.WithColor(rgb), RestoreColor, debounce: true);
                break;
            case "polling":
                int hz = OneOf(Ry5088Protocol.PollingHz, value.GetInt32());
                var oldHz = PollingHz;
                if (hz == oldHz) break;
                PollingHz = hz;
                Apply("polling", () => keyboard.WritePollingHzAsync(hz), "polling rate", () => PollingHz = oldHz);
                break;
            case "sleep" when Sleep is { } oldSleep:
                int seconds = value.GetInt32();
                if (seconds == oldSleep.WirelessSleep) break;
                var sleep = oldSleep with { WirelessSleep = OneOf(SleepSeconds, seconds) };
                Sleep = sleep;
                Apply("sleep", () => keyboard.WriteSleepAsync(sleep), "sleep time", () => Sleep = oldSleep);
                break;
            default:
                throw new InvalidOperationException($"unknown keyboard setting {key}");
        }
    }

    static Ry5088Lighting RestoreColor(Ry5088Lighting lighting, Ry5088Lighting old) => lighting with { ColorMode = old.ColorMode, Rgb = old.Rgb };

    /// <summary>
    /// Shows a change and writes it. Each write sends the whole block, so a debounced one takes the block as it is
    /// when it fires, and a failed one restores only the fields it changed.
    /// </summary>
    void Change(string what, Func<Ry5088Lighting, Ry5088Lighting> change, Func<Ry5088Lighting, Ry5088Lighting, Ry5088Lighting> restore, bool debounce = false)
    {
        if (Lighting is not { } before) return;
        var after = change(before);
        if (after == before) return;
        Lighting = after;
        void Undo() => Lighting = restore(Lighting, before);
        if (debounce) ApplyDebounced("lighting", () => keyboard.WriteLightingAsync(Lighting), what, Undo);
        else Apply("lighting", () => keyboard.WriteLightingAsync(after), what, Undo);
    }

    protected override async Task LoadCoreAsync()
    {
        var status = await keyboard.ReadStatusAsync();
        if (status.Online)
        {
            Lighting = await keyboard.ReadLightingAsync();
            PollingHz = await keyboard.ReadPollingHzAsync();
            Sleep = await TryReadSleepAsync();
        }
        Show(status);
    }

    /// <summary>
    /// This read can time out while Akko Cloud uses the dongle. That hides only the sleep control: old times aren't
    /// kept, because the next write would send them all back.
    /// </summary>
    async Task<Ry5088Sleep?> TryReadSleepAsync()
    {
        try
        {
            return await keyboard.ReadSleepAsync();
        }
        catch (TimeoutException ex)
        {
            Log.Warn($"Sleep times on {Name}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Re-reads battery and connection; a keyboard that just woke, or whose sleep times are missing, gets a full load.</summary>
    public async Task RefreshStatusAsync()
    {
        bool wasOnline = IsOnline;
        Show(await keyboard.ReadStatusAsync());
        if (IsOnline && (!wasOnline || Sleep is null)) await LoadAsync();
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
