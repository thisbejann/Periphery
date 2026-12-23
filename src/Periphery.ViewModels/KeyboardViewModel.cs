using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Periphery.Core.Devices;
using Periphery.Core.Keyboard;
using static Periphery.Core.Keyboard.EvisionConfig;

namespace Periphery.ViewModels;

public sealed partial class KeyboardViewModel(Peripheral device, IEvisionKeyboard keyboard, TimeProvider time) : DeviceViewModel(device, time)
{
    EvisionConfig? _config;

    public IReadOnlyList<Option<int>> EffectOptions { get; private set; } = BuildEffects(null);
    public IReadOnlyList<Option<int>> PollingOptions { get; } =
        PollingHz.Select((hz, i) => new Option<int>(i, $"{hz} Hz")).ToList();
    public IReadOnlyList<string> Swatches { get; } = DefaultSwatches;
    internal static readonly string[] DefaultSwatches =
        ["#FF0000", "#FF7A00", "#FFD400", "#00FF00", "#00E5FF", "#0000FF", "#8A00FF", "#FF00C8", "#FFFFFF"];

    [ObservableProperty] public partial Option<int>? Effect { get; set; }
    [ObservableProperty] public partial int Brightness { get; set; }
    /// <summary>0 = slowest, 4 = fastest (firmware stores the inverse).</summary>
    [ObservableProperty] public partial int Speed { get; set; }
    [ObservableProperty] public partial bool Rainbow { get; set; }
    [ObservableProperty] public partial bool ReverseDirection { get; set; }
    [ObservableProperty] public partial string ColorHex { get; set; } = "#FFFFFF";
    [ObservableProperty] public partial bool WinLock { get; set; }
    [ObservableProperty] public partial bool WasdSwap { get; set; }
    [ObservableProperty] public partial Option<int>? Polling { get; set; }

    /// <summary>
    /// The effects ATK HUB offers, plus the board's current one if it isn't among them (some boards boot into
    /// a mode ATK never lists; keep it selectable so opening the panel doesn't change it).
    /// </summary>
    static IReadOnlyList<Option<int>> BuildEffects(int? current) =>
        EvisionKeyboard.KnownEffects.Keys
            .Concat(current is { } c && !EvisionKeyboard.KnownEffects.ContainsKey(c) ? [c] : [])
            .Order()
            .Select(i => new Option<int>(i, EvisionKeyboard.KnownEffects.TryGetValue(i, out var name)
                ? $"{i} · {name}"
                : $"{i} · Unlisted (not in ATK HUB)"))
            .ToList();

    /// <summary>The look the 3D keys simulate for each effect. Effects not listed (Custom, unlisted modes) show the colour steadily.</summary>
    static readonly Dictionary<int, string> Patterns = new()
    {
        [1] = "wave", [2] = "clouds", [3] = "bars", [4] = "snow", [5] = "breathe", [6] = "static", [7] = "snow", [8] = "ripple", [9] = "scan", [10] = "ripple",
        [11] = "ripple", [12] = "breathe", [13] = "scan", [14] = "wave", [15] = "rain", [16] = "ripple", [18] = "wave", [20] = "off", [29] = "bars",
    };

    protected override object Look => new KeyboardLook(
        Effect is { } effect && Patterns.TryGetValue(effect.Value, out var pattern) ? pattern : "static",
        Brightness / 4.0, Speed / 4.0, Rainbow, ReverseDirection, ColorHex);

    protected override string LoadedSummary => Brightness == 0 ? "Lights off"
        : $"{(Rainbow ? "Rainbow " : "")}{Effect?.Label.Split(" · ").ElementAtOrDefault(1) ?? Effect?.Label}";

    protected override bool HasPanel => true;

    ChoiceOption[] EffectChoices => [.. EffectOptions.Select(o => new ChoiceOption(o.Value, o.Label))];
    ChoiceOption[] PollingChoices => [.. PollingOptions.Select(o => new ChoiceOption(o.Value, o.Label))];
    ColourControl Colour => new("color", "Colour", ColorHex, Swatches, !Rainbow);

    protected override IReadOnlyList<Control> Cards() =>
    [
        new RangeControl("brightness", "Brightness", Brightness, 0, 4) { Stepper = true, Anchor = "kb.esc" },
        new ToggleControl("rainbow", "Rainbow colors", Rainbow) { Anchor = "kb.edge" },
        Colour with { Anchor = "kb.center" },
        new RangeControl("speed", "Speed", Speed, 0, 4) { Anchor = "kb.arrows" },
        new ChoiceControl("effect", "Effect", Effect?.Value, EffectChoices) { Anchor = "kb.space" },
        new ChoiceControl("polling", "Polling rate", Polling?.Value, PollingChoices) { Anchor = "kb.port" },
    ];

    protected override IReadOnlyList<ControlSection> Sections() =>
    [
        new("Lighting",
        [
            new ChoiceControl("effect", "Effect", Effect?.Value, EffectChoices),
            new RangeControl("brightness", "Brightness", Brightness, 0, 4),
            new RangeControl("speed", "Speed", Speed, 0, 4),
            new ToggleControl("reverse", "Reverse direction", ReverseDirection),
            new ToggleControl("rainbow", "Rainbow colors", Rainbow),
            Colour,
        ]),
        new("Keyboard",
        [
            new ChoiceControl("polling", "Polling rate", Polling?.Value, PollingChoices),
            new ToggleControl("winLock", "Lock Windows key", WinLock),
            new ToggleControl("wasdSwap", "Swap WASD and arrows", WasdSwap),
        ]),
    ];

    protected override void SetCore(string key, JsonElement value)
    {
        switch (key)
        {
            case "effect": Effect = EffectOptions.First(o => o.Value == value.GetInt32()); break;
            case "brightness": Brightness = Math.Clamp(value.GetInt32(), 0, 4); break;
            case "speed": Speed = Math.Clamp(value.GetInt32(), 0, 4); break;
            case "rainbow": Rainbow = value.GetBoolean(); break;
            case "reverse": ReverseDirection = value.GetBoolean(); break;
            case "color": PickColor(TryParseColor(value.GetString()) ?? throw new FormatException("not a #RRGGBB colour")); break;
            case "winLock": WinLock = value.GetBoolean(); break;
            case "wasdSwap": WasdSwap = value.GetBoolean(); break;
            case "polling": Polling = PollingOptions.First(o => o.Value == value.GetInt32()); break;
            default: throw new InvalidOperationException($"unknown keyboard setting {key}");
        }
    }

    protected override async Task LoadCoreAsync()
    {
        _config = await keyboard.ReadConfigAsync();
        Show(_config);
        Badge = null;
    }

    void Show(EvisionConfig c)
    {
        EffectOptions = BuildEffects(c[LedMode]);
        OnPropertyChanged(nameof(EffectOptions));
        Effect = EffectOptions.First(o => o.Value == c[LedMode]);
        Brightness = Math.Min((int)c[EvisionConfig.Brightness], 4);
        Speed = 4 - Math.Min((int)c[EvisionConfig.Speed], 4);
        Rainbow = c[Colorful] != 0;
        ReverseDirection = c[Direction] != 0;
        ColorHex = $"#{c[Red]:X2}{c[Green]:X2}{c[Blue]:X2}";
        WinLock = c[EvisionConfig.WinLock] != 0;
        WasdSwap = c[EvisionConfig.WasdSwap] != 0;
        Polling = PollingOptions.ElementAtOrDefault(c[PollingRate]);
    }

    /// <summary>
    /// Each write sends the whole config block, so a debounced write snapshots the config when it
    /// fires, not when it was scheduled; otherwise it would undo changes made in between.
    /// </summary>
    void Update(Action<EvisionConfig> change, string what, bool debounce = false)
    {
        if (Loading || _config is null) return;
        var config = _config;
        var before = config.Clone();
        change(config);
        var after = config.Clone();
        void RevertOwnBytes()
        {
            if (config != _config) return;
            for (int i = 0; i < EvisionProtocol.DataLength; i++)
                if (before[i] != after[i]) config[i] = before[i];
            Show(config);
        }
        if (debounce) ApplyDebounced("config", () => keyboard.WriteConfigAsync(config.Clone()), what, RevertOwnBytes);
        else Apply("config", () => keyboard.WriteConfigAsync(after), what, RevertOwnBytes);
    }

    partial void OnEffectChanged(Option<int>? value)
    {
        if (value is not null) Update(c => c[LedMode] = (byte)value.Value, "lighting effect");
    }

    partial void OnBrightnessChanged(int value) => Update(c => c[EvisionConfig.Brightness] = (byte)value, "brightness", debounce: true);
    partial void OnSpeedChanged(int value) => Update(c => c[EvisionConfig.Speed] = (byte)(4 - value), "speed", debounce: true);
    partial void OnRainbowChanged(bool value) => Update(c => c[Colorful] = (byte)(value ? 1 : 0), "rainbow mode");
    partial void OnReverseDirectionChanged(bool value) => Update(c => c[Direction] = (byte)(value ? 1 : 0), "direction");
    partial void OnWinLockChanged(bool value) => Update(c => c[EvisionConfig.WinLock] = (byte)(value ? 1 : 0), "Windows-key lock");
    partial void OnWasdSwapChanged(bool value) => Update(c => c[EvisionConfig.WasdSwap] = (byte)(value ? 1 : 0), "WASD/arrow swap");

    partial void OnPollingChanged(Option<int>? value)
    {
        if (value is not null) Update(c => c[PollingRate] = (byte)value.Value, "polling rate");
    }

    partial void OnColorHexChanged(string value)
    {
        if (TryParseColor(value) is not { } color) return;
        Update(c =>
        {
            c[Red] = color.R;
            c[Green] = color.G;
            c[Blue] = color.B;
        }, "color", debounce: true);
    }

    /// <summary>Picking a colour turns rainbow off, or the colour wouldn't show.</summary>
    void PickColor((byte R, byte G, byte B) color)
    {
        Rainbow = false;
        ColorHex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    internal static (byte R, byte G, byte B)? TryParseColor(string? hex)
    {
        if (hex is null) return null;
        var s = hex.Trim().TrimStart('#');
        if (s.Length != 6 || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)) return null;
        return ((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }
}
