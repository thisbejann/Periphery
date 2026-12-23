using HidSharp;
using Periphery.Core.Devices;
using Periphery.Core.Headset;
using Periphery.Core.Keyboard;
using Periphery.Core.Mouse;

namespace Periphery.Core;

/// <summary>Discovers supported mice, keyboards and headsets and keeps the list current on hot-plug.</summary>
public sealed class DeviceManager : IDisposable
{
    const uint GenericMouse = 0x0001_0002, GenericKeyboard = 0x0001_0006;

    readonly SemaphoreSlim _scanGate = new(1, 1);
    readonly Dictionary<string, Peripheral> _devices = [];
    readonly Lazy<ConfLib?> _confLib = new(ConfLib.TryOpen);
    readonly Timer _debounce;
    readonly Timer _periodic;
    bool _disposed;

    public DeviceManager()
    {
        _debounce = new Timer(_ => _ = RescanAsync());
        _periodic = new Timer(_ => _ = RescanAsync(), null, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15));
        DeviceList.Local.Changed += OnHidChanged;
    }

    /// <summary>Raised (on a pool thread) after a scan that added or removed devices.</summary>
    public event EventHandler? DevicesChanged;

    public IReadOnlyList<Peripheral> Devices
    {
        get
        {
            lock (_devices) return _devices.Values.OrderBy(d => d.Kind).ThenBy(d => d is UnsupportedPeripheral).ToList();
        }
    }

    void OnHidChanged(object? sender, DeviceListChangedEventArgs e) => _debounce.Change(700, Timeout.Infinite);

    public async Task RescanAsync()
    {
        if (_disposed || !await _scanGate.WaitAsync(0)) return;
        try
        {
            var found = new Dictionary<string, Func<Task<Peripheral?>>>();
            CollectHid(found);
            CollectHeadsets(found);

            bool changed = false;
            List<string> stale;
            lock (_devices) stale = _devices.Keys.Where(id => !found.ContainsKey(id)).ToList();
            foreach (var id in stale)
            {
                Peripheral? gone;
                lock (_devices) { _devices.Remove(id, out gone); }
                gone?.Dispose();
                Log.Info($"Removed {id}");
                changed = true;
            }

            foreach (var (id, create) in found)
            {
                bool known;
                lock (_devices) known = _devices.ContainsKey(id);
                if (known) continue;
                var device = await create();
                if (device is null) continue;
                lock (_devices) _devices[id] = device;
                Log.Info($"Added {device.Kind} '{device.Name}' ({device.Detail})");
                changed = true;
            }

            if (changed) DevicesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            Log.Error("Device scan failed", ex);
        }
        finally
        {
            _scanGate.Release();
        }
    }

    static void CollectHid(Dictionary<string, Func<Task<Peripheral?>>> found)
    {
        var hid = DeviceList.Local.GetHidDevices().ToList();
        var claimed = new HashSet<(int, int)>();

        foreach (var device in hid)
        {
            if (CompxMouse.IsCandidate(device))
            {
                claimed.Add((device.VendorID, device.ProductID));
                found[device.DevicePath] = async () => await CompxMouse.TryCreateAsync(device, device.DevicePath);
            }
            else if (EvisionKeyboard.IsCandidate(device))
            {
                claimed.Add((device.VendorID, device.ProductID));
                found[device.DevicePath] = async () => await EvisionKeyboard.TryCreateAsync(device, device.DevicePath);
            }
            else if (Ry5088Dongle.IsCandidate(device))
            {
                claimed.Add((device.VendorID, device.ProductID));
                found[device.DevicePath] = async () => await RongyuanKeyboard.TryCreateAsync(device, device.DevicePath);
            }
        }

        // Anything else that presents itself as a mouse or keyboard is listed without settings.
        foreach (var group in hid.GroupBy(d => (d.VendorID, d.ProductID)))
        {
            if (claimed.Contains(group.Key) || group.Key.VendorID == 0) continue;
            var usages = group.SelectMany(TopLevelUsages).ToHashSet();
            PeripheralKind? kind = usages.Contains(GenericMouse) ? PeripheralKind.Mouse
                : usages.Contains(GenericKeyboard) ? PeripheralKind.Keyboard
                : null;
            if (kind is null) continue;
            var first = group.First();
            var name = SafeProductName(first) ?? $"{kind} {group.Key.VendorID:X4}:{group.Key.ProductID:X4}";
            var id = $"unsupported:{group.Key.VendorID:X4}:{group.Key.ProductID:X4}";
            var k = kind.Value;
            found[id] = () => Task.FromResult<Peripheral?>(new UnsupportedPeripheral(id, k, name,
                $"No vendor protocol known · {group.Key.VendorID:X4}:{group.Key.ProductID:X4}"));
        }
    }

    void CollectHeadsets(Dictionary<string, Func<Task<Peripheral?>>> found)
    {
        try
        {
            var claimedEndpoints = new HashSet<string>();
            if (_confLib.Value is { } lib)
            {
                var (speaker, mic) = lib.Refresh();
                if (speaker is { } spk)
                {
                    var speakerName = lib.Get(spk, "GetDeviceFriendlyName");
                    var micName = mic is { } m ? lib.Get(m, "GetDeviceFriendlyName") : null;
                    var speakerEp = EndpointAudio.FindByFriendlyName(speakerName).FirstOrDefault(e => !e.IsCapture);
                    var micEp = EndpointAudio.FindByFriendlyName(micName).FirstOrDefault(e => e.IsCapture);
                    var name = AudioHeadset.DeviceNameFromEndpoint(speakerName ?? "C-Media headset");
                    var id = $"audio:{speakerEp?.Id ?? "cmedia"}";
                    if (speakerEp is not null) claimedEndpoints.Add(speakerEp.Id);
                    if (micEp is not null) claimedEndpoints.Add(micEp.Id);
                    found[id] = () => Task.FromResult<Peripheral?>(new CMediaHeadset(lib, spk, mic, name, speakerEp, micEp, DongleFor(name)));
                }
            }

            // Generic headsets: volume/mute only, pairing render and capture endpoints by device name.
            foreach (var group in EndpointAudio.FindHeadsets()
                         .Where(e => !claimedEndpoints.Contains(e.Id))
                         .GroupBy(e => AudioHeadset.DeviceNameFromEndpoint(e.FriendlyName)))
            {
                var speaker = group.FirstOrDefault(e => !e.IsCapture);
                var mic = group.FirstOrDefault(e => e.IsCapture);
                var name = group.Key;
                found[$"audio:{speaker?.Id ?? mic?.Id}"] = () =>
                    Task.FromResult<Peripheral?>(new AudioHeadset(name, speaker, mic, "Windows audio controls", DongleFor(name)));
            }
        }
        catch (Exception ex)
        {
            Log.Error("Headset scan failed", ex);
        }
    }

    /// <summary>The MCHOSE dongle whose HID product name matches the headset's audio name, if one is plugged in.</summary>
    static McHoseDongle? DongleFor(string headsetName) => McHoseDongle.TryOpen(headsetName);

    static IEnumerable<uint> TopLevelUsages(HidDevice device)
    {
        try
        {
            return device.GetReportDescriptor().DeviceItems.SelectMany(i => i.Usages.GetAllValues()).ToList();
        }
        catch
        {
            return [];
        }
    }

    static string? SafeProductName(HidDevice device)
    {
        try { return device.GetProductName(); }
        catch { return null; }
    }

    public void Dispose()
    {
        _disposed = true;
        DeviceList.Local.Changed -= OnHidChanged;
        _debounce.Dispose();
        _periodic.Dispose();
        lock (_devices)
        {
            foreach (var d in _devices.Values) d.Dispose();
            _devices.Clear();
        }
        if (_confLib.IsValueCreated) _confLib.Value?.Dispose();
    }
}
