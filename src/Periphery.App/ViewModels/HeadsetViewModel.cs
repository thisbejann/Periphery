using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Periphery.Core;
using Periphery.Core.Headset;

namespace Periphery.App.ViewModels;

public sealed partial class EqBandViewModel(HeadsetViewModel owner, int index, string label) : ObservableObject
{
    public int Index { get; } = index;
    public string Label { get; } = label;

    [ObservableProperty] public partial int Gain { get; set; }

    partial void OnGainChanged(int value) => owner.OnBandChanged(this);

    public override string ToString() => $"{Label} band";
}

public sealed partial class EffectToggleViewModel(HeadsetViewModel owner, CMediaToggle toggle) : ObservableObject
{
    public CMediaToggle Toggle { get; } = toggle;
    public string Label => Toggle.Label;

    [ObservableProperty] public partial bool IsOn { get; set; }

    partial void OnIsOnChanged(bool value) => owner.OnToggleChanged(this);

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
    readonly CMediaHeadset? _cmedia;
    bool _applyingPreset;

    public HeadsetViewModel(AudioHeadset headset) : base(headset)
    {
        _headset = headset;
        _cmedia = headset as CMediaHeadset;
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
    public int EqMin => CMediaHeadset.EqMinDb;
    public int EqMax => CMediaHeadset.EqMaxDb;
    public IReadOnlyList<Option<int[]>> EqPresets => Presets;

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
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BatteryText), nameof(Charging))] public partial HeadsetPower Power { get; set; }
    [ObservableProperty] public partial int? BatteryPercent { get; set; }

    public bool Charging => Power == HeadsetPower.Charging;

    public string BatteryText => Power switch
    {
        HeadsetPower.Charging => "Charging",
        HeadsetPower.Charged => "Fully charged",
        _ => "On battery",
    };

    protected override async Task LoadCoreAsync()
    {
        // Re-read on every load so a colour picked in MCHOSE HUB shows up the next time the flyout opens.
        if (McHoseHeadsetSkins.Find(Name) is { } skin) ShowSkin(skin.Name, skin.Swatch, "Headsets", skin.Image);
        else ClearSkin();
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

    partial void OnVolumeChanged(int value)
    {
        UpdateBadge();
        if (_headset.Speaker is { } s) ApplyDebounced("volume", () => EndpointAudio.SetVolumeAsync(s.Id, value), "volume", 60);
    }

    partial void OnMutedChanged(bool value)
    {
        UpdateBadge();
        if (_headset.Speaker is { } s) Apply(() => EndpointAudio.SetMuteAsync(s.Id, value), "mute");
    }

    partial void OnMicVolumeChanged(int value)
    {
        if (_headset.Mic is { } m) ApplyDebounced("micVolume", () => EndpointAudio.SetVolumeAsync(m.Id, value), "mic volume", 60);
    }

    partial void OnMicMutedChanged(bool value)
    {
        if (_headset.Mic is { } m) Apply(() => EndpointAudio.SetMuteAsync(m.Id, value), "mic mute");
    }

    partial void OnEqEnabledChanged(bool value)
    {
        if (_cmedia is { } c) Apply(() => c.SetToggleAsync(CMediaHeadset.EqEnabled, CMediaTarget.Speaker, value), "EQ");
    }

    partial void OnEqPresetChanged(Option<int[]>? value)
    {
        if (Loading || value is null) return;
        _applyingPreset = true;
        foreach (var band in Bands) band.Gain = value.Value[band.Index];
        _applyingPreset = false;
        if (!EqEnabled) EqEnabled = true;
    }

    internal void OnBandChanged(EqBandViewModel band)
    {
        if (_cmedia is not { } c) return;
        if (!_applyingPreset && EqPreset is { } p && p.Value[band.Index] != band.Gain) EqPreset = null;
        int index = band.Index, gain = band.Gain;
        ApplyDebounced($"eq{index}", () => c.SetEqBandAsync(index, gain), "EQ band", 120);
    }

    internal void OnToggleChanged(EffectToggleViewModel effect)
    {
        if (_cmedia is not { } c) return;
        var t = effect.Toggle;
        bool on = effect.IsOn;
        Apply(() => c.SetToggleAsync(t.Property, t.Target, on), t.Label);
    }
}
