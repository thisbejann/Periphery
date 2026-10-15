using NAudio.CoreAudioApi;

namespace Periphery.Core.Headset;

public sealed record EndpointInfo(string Id, string FriendlyName, bool IsCapture);

public sealed record EndpointLevel(int VolumePercent, bool Muted);

/// <summary>Windows Core Audio endpoint volume/mute. Each call uses a fresh enumerator on a pool thread.</summary>
public static class EndpointAudio
{
    const int FormFactorHeadphones = 3, FormFactorHeadset = 5;

    public static IReadOnlyList<EndpointInfo> FindByFriendlyName(string? friendlyName) => Enumerate(
        d => friendlyName is not null && string.Equals(d.FriendlyName, friendlyName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Active endpoints whose form factor is headphones or headset.</summary>
    public static IReadOnlyList<EndpointInfo> FindHeadsets() => Enumerate(d =>
    {
        try
        {
            if (!d.Properties.Contains(PropertyKeys.PKEY_AudioEndpoint_FormFactor)) return false;
            var value = d.Properties[PropertyKeys.PKEY_AudioEndpoint_FormFactor].Value;
            return value is uint ff && ff is FormFactorHeadphones or FormFactorHeadset;
        }
        catch
        {
            return false;
        }
    });

    static IReadOnlyList<EndpointInfo> Enumerate(Func<MMDevice, bool> predicate)
    {
        using var enumerator = new MMDeviceEnumerator();
        var result = new List<EndpointInfo>();
        foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
        {
            foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
            {
                using (device)
                {
                    if (predicate(device)) result.Add(new EndpointInfo(device.ID, device.FriendlyName, flow == DataFlow.Capture));
                }
            }
        }
        return result;
    }

    public static Task<EndpointLevel?> GetAsync(string endpointId) => Task.Run(() =>
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDevice(endpointId);
            var volume = device.AudioEndpointVolume;
            return (EndpointLevel?)new EndpointLevel((int)Math.Round(volume.MasterVolumeLevelScalar * 100), volume.Mute);
        }
        catch (Exception ex)
        {
            Log.Warn($"Endpoint read failed: {ex.Message}");
            return null;
        }
    });

    public static Task SetVolumeAsync(string endpointId, int percent) => Task.Run(() =>
    {
        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDevice(endpointId);
        device.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(percent, 0, 100) / 100f;
    });

    public static Task SetMuteAsync(string endpointId, bool muted) => Task.Run(() =>
    {
        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDevice(endpointId);
        device.AudioEndpointVolume.Mute = muted;
    });
}
