using System.Text.Json.Serialization;

namespace Periphery.ViewModels;

/// <summary>
/// One thing the flyout draws for a device: a setting or a read-only status. The page renders whatever arrives
/// and knows nothing about the device. A change comes back to <see cref="DeviceViewModel.Set"/> under <see cref="Key"/>.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ToggleControl), "toggle")]
[JsonDerivedType(typeof(ChoiceControl), "choice")]
[JsonDerivedType(typeof(RangeControl), "range")]
[JsonDerivedType(typeof(ColourControl), "colour")]
[JsonDerivedType(typeof(StagesControl), "stages")]
[JsonDerivedType(typeof(BandsControl), "bands")]
[JsonDerivedType(typeof(InfoControl), "info")]
[JsonDerivedType(typeof(BatteryControl), "battery")]
[JsonDerivedType(typeof(AwayControl), "away")]
public abstract record Control
{
    readonly string? _name;

    protected Control(string key, string label)
    {
        Key = key;
        Label = string.IsNullOrWhiteSpace(label) ? throw new ArgumentException($"Control {key} needs a label", nameof(label)) : label;
    }

    public string Key { get; }
    public string Label { get; }

    /// <summary>What a screen reader announces, when the visible label isn't enough ("Microphone" is "Mute microphone").</summary>
    public string Name
    {
        get => _name ?? Label;
        init => _name = string.IsNullOrWhiteSpace(value) ? throw new ArgumentException($"Control {Key} needs a name", nameof(value)) : value;
    }

    /// <summary>The point on the 3D model a card's leader line joins, e.g. "hs.mic". Only cards have one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Anchor { get; init; }
}

public sealed record ToggleControl(string Key, string Label, bool Value) : Control(Key, Label)
{
    /// <summary>A card's words for off and on, when they aren't "Off" and "On".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Text { get; init; }

    /// <summary>On means something is silenced: a card shows it as a warning, and off as the active state.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Mute { get; init; }

    /// <summary>The glyphs for off and on, when this is drawn as the small button in a <see cref="RangeControl"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Icons { get; init; }
}

public sealed record ChoiceOption(object Value, string Label);

public sealed record ChoiceControl(string Key, string Label, object? Value, IReadOnlyList<ChoiceOption> Options) : Control(Key, Label);

public sealed record RangeControl(string Key, string Label, int Value, int Min, int Max) : Control(Key, Label)
{
    public string Unit { get; init; } = "";

    /// <summary>A card draws − and + buttons instead of a slider, for a range of a few steps.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Stepper { get; init; }

    /// <summary>A toggle drawn before the slider on a card, like the mute button beside a volume.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ToggleControl? Lead { get; init; }
}

/// <summary>
/// A colour, as <c>#RRGGBB</c>. A card offers the swatches; a panel row adds a box for typing any colour.
/// <see cref="Selected"/> is false when the device isn't showing this colour, as under a rainbow effect.
/// </summary>
public sealed record ColourControl(string Key, string Label, string Value, IReadOnlyList<string> Swatches, bool Selected) : Control(Key, Label);

/// <summary>A list of editable values, one active. Picking one sends <c>{ active }</c>, editing one <c>{ index, dpi }</c>.</summary>
public sealed record StagesControl(string Key, string Label, int Active, IReadOnlyList<int> Stages, bool Editable) : Control(Key, Label);

public sealed record Band(string Label, int Value);

/// <summary>A row of vertical sliders. Moving one sends <c>{ index, gain }</c>.</summary>
public sealed record BandsControl(string Key, string Label, IReadOnlyList<Band> Bands, int Min, int Max, bool Enabled) : Control(Key, Label);

/// <summary>A read-only fact, with a colour chip if it names a colour.</summary>
public sealed record InfoControl(string Key, string Label, string Value) : Control(Key, Label)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Swatch { get; init; }

    /// <summary>A tooltip saying where the fact comes from.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Source { get; init; }
}

public sealed record BatteryControl(string Key, string Label, int? Value, string? Note) : Control(Key, Label);

/// <summary>The device isn't answering. The card says so, how to wake it, and offers a retry.</summary>
public sealed record AwayControl(string Key, string Label, string Value, string Hint) : Control(Key, Label);

/// <summary>A titled group of rows in the "All settings" panel.</summary>
public sealed record ControlSection(string Title, IReadOnlyList<Control> Controls, string? Note = null);

/// <summary>What the 3D keyboard shows. <see cref="Pattern"/> is a look the desk knows, not a firmware effect number.</summary>
public sealed record KeyboardLook(string Pattern, double Level, double Speed, bool Rainbow, bool Reverse, string Color);

public sealed record MouseLook(string? Hex);

public sealed record HeadsetLook(string? Hex, bool MicMuted, int Volume);
