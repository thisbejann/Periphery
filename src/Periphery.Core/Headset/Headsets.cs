using Periphery.Core.Devices;

namespace Periphery.Core.Headset;

/// <summary>
/// A headset with Windows-level volume and mute for its speaker and microphone endpoints, and battery and
/// on/off state when its wireless dongle reports them.
/// </summary>
public class AudioHeadset(string name, EndpointInfo? speaker, EndpointInfo? mic, string detail, McHoseDongle? dongle = null) : Peripheral
{
    public override string Id => $"audio:{speaker?.Id ?? mic?.Id}";
    public override PeripheralKind Kind => PeripheralKind.Headset;
    public override string Name => name;
    public override string Detail => detail;
    public EndpointInfo? Speaker => speaker;
    public EndpointInfo? Mic => mic;
    public virtual bool HasBattery => dongle is not null;

    /// <summary>Battery and power state from the dongle; null if this headset has none we can read.</summary>
    public virtual Task<HeadsetBattery>? ReadBatteryAsync() => dongle?.ReadBatteryAsync();

    public override void Dispose() => dongle?.Dispose();

    /// <summary>"Speakers (MCHOSE V9 PRO)" -> "MCHOSE V9 PRO".</summary>
    public static string DeviceNameFromEndpoint(string friendlyName)
    {
        var open = friendlyName.IndexOf('(');
        var close = friendlyName.LastIndexOf(')');
        return open >= 0 && close > open ? friendlyName[(open + 1)..close].Trim() : friendlyName;
    }
}

public enum CMediaTarget { Speaker, Mic }

public sealed record CMediaToggle(string Property, string Label, CMediaTarget Target);

/// <summary>The driver-side DSP settings of a C-Media headset.</summary>
public interface ICMediaHeadset
{
    Task<bool?> GetToggleAsync(string property, CMediaTarget target);
    Task SetToggleAsync(string property, CMediaTarget target, bool enabled);
    Task<int[]> GetEqAsync();
    Task SetEqBandAsync(int band, int db);
}

/// <summary>Headset on a C-Media chip with driver-side DSP (EQ, Xear surround, voice effects) via osConfLib.</summary>
public sealed class CMediaHeadset(
    ConfLib lib, ConfLibDevice speakerDevice, ConfLibDevice? micDevice, string name, EndpointInfo? speaker, EndpointInfo? mic,
    McHoseDongle? dongle)
    : AudioHeadset(name, speaker, mic, "C-Media driver (MCHOSE HUB SDK)", dongle), ICMediaHeadset
{
    public const int EqBands = 10;
    public const int EqMinDb = -12, EqMaxDb = 12;
    public const string EqEnabled = "Enable_EQ_GFX";

    /// <summary>Centre frequencies of the 10-band C-Media graphic EQ.</summary>
    public static readonly string[] EqBandLabels = ["31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"];

    /// <summary>On/off effects whose property names were confirmed against the V9 PRO driver.</summary>
    public static readonly IReadOnlyList<CMediaToggle> Toggles =
    [
        new("Enable_CONLAB_HPSPK_LFX", "Virtual 7.1 surround", CMediaTarget.Speaker),
        new("Enable_VIRTUALBASS_LFX", "Virtual bass", CMediaTarget.Speaker),
        new("Enable_VOICECLARITY_LFX", "Voice clarity", CMediaTarget.Speaker),
        new("Enable_AUDIOBRILLIANT_LFX", "Audio brilliance", CMediaTarget.Speaker),
        new("Enable_ADAPTIVEVOLUME_GFX", "Adaptive volume", CMediaTarget.Speaker),
        new("AI_NR_Enable", "AI noise reduction", CMediaTarget.Mic),
        new("NR_Enable", "Mic noise reduction", CMediaTarget.Mic),
    ];

    ConfLibDevice? Device(CMediaTarget target) => target == CMediaTarget.Speaker ? speakerDevice : micDevice;

    public static string EqProperty(int band) => $"EQ_Slider{band + 1}";

    public Task<bool?> GetToggleAsync(string property, CMediaTarget target) => Task.Run(() =>
    {
        if (Device(target) is not { } device) return null;
        return lib.GetInt(device, property) is { } value ? value != 0 : (bool?)null;
    });

    public Task SetToggleAsync(string property, CMediaTarget target, bool enabled) => Task.Run(() =>
    {
        if (Device(target) is not { } device || !lib.Set(device, property, enabled ? 1 : 0))
            throw new IOException($"driver rejected {property}");
    });

    public Task<int[]> GetEqAsync() => Task.Run(() =>
        Enumerable.Range(0, EqBands).Select(b => lib.GetInt(speakerDevice, EqProperty(b)) ?? 0).ToArray());

    public Task SetEqBandAsync(int band, int db) => Task.Run(() =>
    {
        if (!lib.Set(speakerDevice, EqProperty(band), Math.Clamp(db, EqMinDb, EqMaxDb)))
            throw new IOException($"driver rejected {EqProperty(band)}");
    });
}
