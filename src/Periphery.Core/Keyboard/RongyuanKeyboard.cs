using HidSharp;
using Periphery.Core.Devices;
using Periphery.Core.Hid;
using static Periphery.Core.Keyboard.Ry5088Protocol;

namespace Periphery.Core.Keyboard;

/// <summary><see cref="Identity"/> is null while the keyboard is offline or hasn't answered yet.</summary>
public sealed record RongyuanStatus(bool Online, int Battery, Ry5088Paired Paired, Ry5088Identity? Identity);

public interface IRongyuanKeyboard
{
    Task<RongyuanStatus> ReadStatusAsync();
    Task<Ry5088Lighting> ReadLightingAsync();
    /// <summary>Writes the lighting and reads it back. Throws when the keyboard didn't take it.</summary>
    Task WriteLightingAsync(Ry5088Lighting lighting);
    /// <summary>Null for a polling code this driver doesn't know.</summary>
    Task<int?> ReadPollingHzAsync();
    Task WritePollingHzAsync(int hz);
    Task<Ry5088Sleep> ReadSleepAsync();
    Task WriteSleepAsync(Ry5088Sleep sleep);
}

/// <summary>
/// A Rongyuan ry5088 keyboard behind its 2.4G dongle. The dongle is the HID device, so this exists while the
/// keyboard sleeps, is off or is out of range; its model is known once it has answered.
/// </summary>
public sealed class RongyuanKeyboard : Peripheral, IRongyuanKeyboard
{
    const int ReadBacks = 3, ReadBackIntervalMs = 100;

    readonly HidDevice _device;
    readonly Lock _gate = new();
    Ry5088Dongle? _dongle;
    Ry5088Identity? _identity;
    bool _disposed;

    RongyuanKeyboard(HidDevice device, Ry5088Dongle dongle, string id)
    {
        _device = device;
        _dongle = dongle;
        Id = id;
        ProductName = device.GetProductName();
    }

    string ProductName { get; }

    public override string Id { get; }
    public override PeripheralKind Kind => PeripheralKind.Keyboard;
    public override string Name => _identity is { } id ? AkkoModelCatalog.Find(id.DeviceId)?.DisplayName ?? ProductName : ProductName;
    public override string Detail => "Rongyuan ry5088 protocol · 2.4G dongle";

    public static async Task<RongyuanKeyboard?> TryCreateAsync(HidDevice device, string id)
    {
        if (Ry5088Dongle.TryOpen(device) is not { } dongle) return null;
        var keyboard = new RongyuanKeyboard(device, dongle, id);
        try
        {
            await keyboard.ReadStatusAsync();
            return keyboard;
        }
        catch (Exception ex)
        {
            Log.Warn($"ry5088 probe failed on {device.DevicePath}: {ex.Message}");
            keyboard.Dispose();
            return null;
        }
    }

    public Task<RongyuanStatus> ReadStatusAsync() => RunAsync(dongle =>
    {
        var status = dongle.ReadStatus();
        if (status.KeyboardOnline && _identity is null)
        {
            try
            {
                _identity = ParseIdentity(dongle.Query(Command.GetUsbVersion));
            }
            catch (TimeoutException ex)
            {
                // Only the name depends on it, and the next status read asks again.
                Log.Warn($"ry5088 identity: {ex.Message}");
            }
        }
        return new RongyuanStatus(status.KeyboardOnline, status.KeyboardBattery, status.Paired, status.KeyboardOnline ? _identity : null);
    });

    public Task<ushort> ReadRfVersionAsync() => RunAsync(dongle => ParseRfVersion(dongle.Query(Command.GetRfVersion))!.Value);
    public Task<Ry5088Lighting> ReadLightingAsync() => RunAsync(ReadLighting);

    public Task WriteLightingAsync(Ry5088Lighting lighting) => WriteAsync(LightingFrame(lighting), ReadLighting, lighting, "lighting");

    static Ry5088Lighting ReadLighting(Ry5088Dongle dongle) => ParseLighting(dongle.Query(Command.GetLedParam))!;

    /// <summary>
    /// The keyboard never confirms a write, and one another program interrupts is lost silently,
    /// so a write counts only once the value reads back.
    /// </summary>
    Task<T> WriteAsync<T>(byte[] frame, Func<Ry5088Dongle, T> read, T expected, string what) => RunAsync(dongle =>
    {
        dongle.Write(frame);
        for (int i = 0; i < ReadBacks; i++)
        {
            if (i > 0) Thread.Sleep(ReadBackIntervalMs);
            if (EqualityComparer<T>.Default.Equals(read(dongle), expected)) return expected;
        }
        throw new InvalidDataException($"the keyboard kept its old {what}");
    });

    public Task<int?> ReadPollingHzAsync() => RunAsync(ReadPollingHz);
    public Task WritePollingHzAsync(int hz) => WriteAsync(PollingFrame(hz), ReadPollingHz, hz, "polling rate");
    public Task<Ry5088Sleep> ReadSleepAsync() => RunAsync(ReadSleep);
    public Task WriteSleepAsync(Ry5088Sleep sleep) => WriteAsync(SleepFrame(sleep), ReadSleep, sleep, "sleep times");

    static int? ReadPollingHz(Ry5088Dongle dongle) => ParsePollingHz(dongle.Query(Command.GetReport));
    static Ry5088Sleep ReadSleep(Ry5088Dongle dongle) => ParseSleep(dongle.Query(Command.GetSleepTime))!;

    /// <summary>
    /// Runs one exchange on the pool. A handle goes stale when the dongle is replugged faster than a device scan
    /// notices (same path, so it is never removed), so a failed exchange is retried once on a fresh handle.
    /// </summary>
    Task<T> RunAsync<T>(Func<Ry5088Dongle, T> exchange) => Task.Run(() =>
    {
        lock (_gate)
        {
            for (bool retried = false; ; retried = true)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                _dongle ??= Ry5088Dongle.TryOpen(_device) ?? throw new DeviceGoneException($"{ProductName} disconnected");
                try
                {
                    return exchange(_dongle);
                }
                catch (IOException ex)
                {
                    _dongle.Dispose();
                    _dongle = null;
                    if (retried) throw new DeviceGoneException($"{ProductName} disconnected", ex);
                }
            }
        }
    });

    public override void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _dongle?.Dispose();
            _dongle = null;
        }
    }
}
