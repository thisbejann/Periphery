using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Periphery.Core;
using Periphery.Core.Headset;

namespace Periphery.ViewModels;

public sealed partial class EqBandViewModel(HeadsetViewModel owner, int index, string label) : ObservableObject
{
    public int Index { get; } = index;
    public string Label { get; } = label;

    [ObservableProperty] public partial int Gain { get; set; }

    partial void OnGainChanged(int oldValue, int newValue) => owner.OnBandChanged(this, oldValue);

    public override string ToString() => $"{Label} band";
}

public sealed partial class EffectToggleViewModel(HeadsetViewModel owner, CMediaToggle toggle) : ObservableObject
{
    public CMediaToggle Toggle { get; } = toggle;
    public string Label => Toggle.Label;

    [ObservableProperty] public partial bool IsOn { get; set; }

    partial void OnIsOnChanged(bool oldValue, bool newValue) => owner.OnToggleChanged(this, oldValue);

    public override string ToString() => Label;
}

public sealed partial class HeadsetViewModel : DeviceViewModel
{
    static readonly IReadOnlyList<Option<int[]>> Presets =
    [
        new([0, 0, 0, 0, 0, 0, 0, 0, 0, 0], "Flat"),
        new([6, 5, 4, 2, 0, 0, 0, 0, 0, 0], "Bass boost"),
        new([-2, -2, -1, 0, 1, 3, 5, 6, 4, 2], "Footsteps (FPS)"),
        new([-2, -1, 0, 2, 4, 4, 3, 1, 0, -1], "Voice"),
        new([0, 0, 0, 0, 0, 1, 2, 4, 5, 6], "Treble boost"),
        new([4, 3, 1, 0, -1, 0, 1, 3, 4, 4], "Music (V-shape)"),
    ];

    readonly AudioHeadset _headset;
    readonly ICMediaHeadset? _cmedia;

    public HeadsetViewModel(AudioHeadset headset, TimeProvider time) : base(headset, time)
    {
        _headset = headset;
        _cmedia = headset as ICMediaHeadset;
        if (_cmedia is not null)
        {
            for (int i = 0; i < CMediaHeadset.EqBands; i++) Bands.Add(new EqBandViewModel(this, i, CMediaHeadset.EqBandLabels[i]));
            foreach (var t in CMediaHeadset.Toggles)
                (t.Target == CMediaTarget.Speaker ? SoundEffects : MicEffects).Add(new EffectToggleViewModel(this, t));
        }
    }

    public bool HasBattery => _headset.HasBattery;
    public bool HasDsp => _cmedia is not null;
    public bool HasSpeaker => _headset.Speaker is not null;
    public bool HasMic => _headset.Mic is not null;

    public ObservableCollection<EqBandViewModel> Bands { get; } = [];
    public ObservableCollection<EffectToggleViewModel> SoundEffects { get; } = [];
    public ObservableCollection<EffectToggleViewModel> MicEffects { get; } = [];

    [ObservableProperty] public partial int Volume { get; set; }
    [ObservableProperty] public partial bool Muted { get; set; }
    [ObservableProperty] public partial int MicVolume { get; set; }
    [ObservableProperty] public partial bool MicMuted { get; set; }
    [ObservableProperty] public partial bool EqEnabled { get; set; }
    [ObservableProperty] public partial Option<int[]>? EqPreset { get; set; }

    /// <summary>False when the dongle says the headset is off or out of range. Headsets without a dongle count as on.</summary>
    [ObservableProperty] public partial bool IsOn { get; set; } = true;
    [ObservableProperty] public partial HeadsetPower Power { get; set; }
    [ObservableProperty] public partial int? BatteryPercent { get; set; }

    protected override string LoadedSummary => !IsOn ? "Off"
        : BatteryPercent is { } battery ? $"{battery}%"
        : Muted ? "Muted" : $"{Volume}%";

    protected override int Rank => HasDsp ? 2 : 1;

    protected override object Look => new HeadsetLook(Swatch, MicMuted, HasSpeaker ? Volume : 60);

    protected override bool HasPanel => HasDsp;

    string PowerLabel => Power switch
    {
        HeadsetPower.Charging => "Charging",
        HeadsetPower.Charged => "Fully charged",
        _ => "On battery",
    };

    protected override string? Footer => HasBattery && IsOn ? $"Battery {BatteryPercent?.ToString(CultureInfo.InvariantCulture) ?? "—"}% · {PowerLabel}" : null;

    ToggleControl MuteHeadphones => new("muted", "Mute headphones", Muted);
    static readonly ChoiceOption[] PresetOptions = [.. Presets.Select(p => new ChoiceOption(p.Label, p.Label))];

    protected override IReadOnlyList<Control> Cards()
    {
        List<Control> cards = [];
        if (!IsOn) cards.Add(new AwayControl("power", "Headset", "Off", "Turn it on, then retry") { Anchor = "hs.cupR" });
        else if (HasBattery) cards.Add(new BatteryControl("battery", "Battery", BatteryPercent, Power is HeadsetPower.Charging or HeadsetPower.Charged ? PowerLabel.ToLowerInvariant() : null) { Anchor = "hs.cupR" });
        if (HasSpeaker)
            cards.Add(new RangeControl("volume", "Volume", Volume, 0, 100) { Unit = "%", Anchor = "hs.plateR", Lead = MuteHeadphones with { Icons = ["🎧", "🔇"] } });
        if (HasMic)
        {
            cards.Add(new RangeControl("micVolume", "Mic level", MicVolume, 0, 100) { Unit = "%", Anchor = "hs.mic" });
            cards.Add(new ToggleControl("micMuted", "Microphone", MicMuted) { Name = "Mute microphone", Text = ["Live", "Muted"], Mute = true, Anchor = "hs.led" });
        }
        if (HasDsp)
        {
            cards.Add(new ToggleControl("eqEnabled", "Equalizer", EqEnabled) { Anchor = "hs.cupL" });
            cards.Add(new ChoiceControl("eqPreset", "EQ preset", EqPreset?.Label, PresetOptions) { Anchor = "hs.cupL2" });
        }
        return cards;
    }

    protected override IReadOnlyList<ControlSection> Sections()
    {
        List<ControlSection> sections = [];
        if (HasSpeaker) sections.Add(new("Headphones", [new RangeControl("volume", "Volume", Volume, 0, 100) { Unit = "%" }, MuteHeadphones]));
        if (HasMic) sections.Add(new("Microphone", [new RangeControl("micVolume", "Mic level", MicVolume, 0, 100) { Unit = "%" }, new ToggleControl("micMuted", "Mute microphone", MicMuted)]));
        if (!HasDsp) return sections;
        sections.Add(new("Equalizer",
        [
            new ToggleControl("eqEnabled", "Equalizer", EqEnabled),
            new ChoiceControl("eqPreset", "Preset", EqPreset?.Label, PresetOptions) { Name = "Equalizer preset" },
            new BandsControl("band", "Bands", [.. Bands.Select(b => new Band(b.Label, b.Gain))], CMediaHeadset.EqMinDb, CMediaHeadset.EqMaxDb, EqEnabled),
        ], $"Band gains in dB (±{CMediaHeadset.EqMaxDb})."));
        sections.Add(new("Effects", EffectRows("effect", SoundEffects)));
        sections.Add(new("Microphone effects", EffectRows("micEffect", MicEffects)));
        return sections;
    }

    static Control[] EffectRows(string key, IEnumerable<EffectToggleViewModel> effects) =>
        [.. effects.Select((e, i) => new ToggleControl($"{key}.{i}", e.Label, e.IsOn))];

    protected override void SetCore(string key, JsonElement value)
    {
        switch (key)
        {
            case "volume": Volume = Math.Clamp(value.GetInt32(), 0, 100); break;
            case "muted": Muted = value.GetBoolean(); break;
            case "micVolume": MicVolume = Math.Clamp(value.GetInt32(), 0, 100); break;
            case "micMuted": MicMuted = value.GetBoolean(); break;
            case "eqEnabled": EqEnabled = value.GetBoolean(); break;
            case "eqPreset": EqPreset = Presets.First(p => p.Label == value.GetString()); break;
            case "band":
                Bands[value.GetProperty("index").GetInt32()].Gain =
                    Math.Clamp(value.GetProperty("gain").GetInt32(), CMediaHeadset.EqMinDb, CMediaHeadset.EqMaxDb);
                break;
            case var _ when EffectRow(key, "effect") is { } row: SoundEffects[row].IsOn = value.GetBoolean(); break;
            case var _ when EffectRow(key, "micEffect") is { } row: MicEffects[row].IsOn = value.GetBoolean(); break;
            default: throw new InvalidOperationException($"unknown headset setting {key}");
        }
    }

    static int? EffectRow(string key, string list) =>
        key.StartsWith($"{list}.", StringComparison.Ordinal) && int.TryParse(key.AsSpan(list.Length + 1), CultureInfo.InvariantCulture, out var row) ? row : null;

    protected override async Task LoadCoreAsync()
    {
        // Re-read on every load so a colour picked in MCHOSE HUB shows up the next time the flyout opens.
        var skin = McHoseHeadsetSkins.Find(Name);
        ShowSkin(skin?.Name, skin?.Swatch);
        RefreshBatteryInBackground();

        if (_headset.Speaker is { } s && await EndpointAudio.GetAsync(s.Id) is { } sl)
        {
            Volume = sl.VolumePercent;
            Muted = sl.Muted;
        }
        if (_headset.Mic is { } m && await EndpointAudio.GetAsync(m.Id) is { } ml)
        {
            MicVolume = ml.VolumePercent;
            MicMuted = ml.Muted;
        }
        UpdateBadge();

        if (_cmedia is null) return;
        EqEnabled = await _cmedia.GetToggleAsync(CMediaHeadset.EqEnabled, CMediaTarget.Speaker) ?? false;
        var gains = await _cmedia.GetEqAsync();
        foreach (var band in Bands) band.Gain = gains[band.Index];
        EqPreset = Presets.FirstOrDefault(p => p.Value.SequenceEqual(gains));
        foreach (var effect in SoundEffects.Concat(MicEffects))
            effect.IsOn = await _cmedia.GetToggleAsync(effect.Toggle.Property, effect.Toggle.Target) ?? false;
    }

    /// <summary>Reads battery and on/off state from the dongle; also run by the periodic battery refresh.</summary>
    public async Task RefreshBatteryAsync()
    {
        if (_headset.ReadBatteryAsync() is not { } read) return;
        var battery = await read;
        IsOn = battery.IsOn;
        Power = battery.Power;
        BatteryPercent = battery.Percent;
        UpdateBadge();
    }

    /// <summary>
    /// Runs the battery read outside the load: with the headset off the dongle never answers and the read takes
    /// ~2 s, and the load ignores every volume, mute and EQ change while it runs.
    /// </summary>
    async void RefreshBatteryInBackground()
    {
        try
        {
            await RefreshBatteryAsync();
        }
        catch (Exception ex)
        {
            Log.Warn($"Headset battery read on {Name}: {ex.Message}");
        }
    }

    /// <summary>Battery level when the dongle reports one, otherwise the volume.</summary>
    void UpdateBadge() => Badge = !IsOn ? "off"
        : BatteryPercent is { } battery ? $"{battery}%"
        : Muted ? "muted" : $"{Volume}%";

    partial void OnVolumeChanged(int oldValue, int newValue)
    {
        UpdateBadge();
        if (_headset.Speaker is { } s)
            ApplyDebounced("volume", () => EndpointAudio.SetVolumeAsync(s.Id, newValue), "volume", () => Volume = oldValue, 60);
    }

    partial void OnMutedChanged(bool oldValue, bool newValue)
    {
        UpdateBadge();
        if (_headset.Speaker is { } s) Apply("mute", () => EndpointAudio.SetMuteAsync(s.Id, newValue), "mute", () => Muted = oldValue);
    }

    partial void OnMicVolumeChanged(int oldValue, int newValue)
    {
        if (_headset.Mic is { } m)
            ApplyDebounced("micVolume", () => EndpointAudio.SetVolumeAsync(m.Id, newValue), "mic volume", () => MicVolume = oldValue, 60);
    }

    partial void OnMicMutedChanged(bool oldValue, bool newValue)
    {
        if (_headset.Mic is { } m) Apply("micMute", () => EndpointAudio.SetMuteAsync(m.Id, newValue), "mic mute", () => MicMuted = oldValue);
    }

    partial void OnEqEnabledChanged(bool oldValue, bool newValue)
    {
        if (_cmedia is { } c)
            Apply($"{CMediaTarget.Speaker}/{CMediaHeadset.EqEnabled}",
                () => c.SetToggleAsync(CMediaHeadset.EqEnabled, CMediaTarget.Speaker, newValue), "EQ", () => EqEnabled = oldValue);
    }

    partial void OnEqPresetChanged(Option<int[]>? value)
    {
        if (Loading || value is null) return;
        foreach (var band in Bands) band.Gain = value.Value[band.Index];
        if (!EqEnabled) EqEnabled = true;
    }

    internal void OnBandChanged(EqBandViewModel band, int oldGain)
    {
        if (_cmedia is not { } c) return;
        if (EqPreset is { } p && p.Value[band.Index] != band.Gain) EqPreset = null;
        int index = band.Index, gain = band.Gain;
        ApplyDebounced($"eq{index}", () => c.SetEqBandAsync(index, gain), "EQ band", () => band.Gain = oldGain, 120);
    }

    internal void OnToggleChanged(EffectToggleViewModel effect, bool wasOn)
    {
        if (_cmedia is not { } c) return;
        var t = effect.Toggle;
        bool on = effect.IsOn;
        Apply($"{t.Target}/{t.Property}", () => c.SetToggleAsync(t.Property, t.Target, on), t.Label, () => effect.IsOn = wasOn);
    }
}
