using HidSharp;
using Periphery.Core.Devices;
using Periphery.Core.Hid;
using static Periphery.Core.Mouse.CompxProtocol;

namespace Periphery.Core.Mouse;

public sealed record MouseBattery(int Percent, bool Charging);

public sealed record MouseSettings
{
    public required int PollingHz { get; init; }
    public required int StageCount { get; init; }
    /// <summary>Zero-based index of the active DPI stage.</summary>
    public required int ActiveStage { get; init; }
    /// <summary>All 8 stored DPI slots (raw), of which the first <see cref="StageCount"/> are in use.</summary>
    public required IReadOnlyList<RawDpi> Stages { get; init; }
    public required int DebounceMs { get; init; }
    public required bool MotionSync { get; init; }
    public required int LedOffSeconds { get; init; }
    public required bool AngleSnapping { get; init; }
    public required bool RippleControl { get; init; }
    public required bool SensorSleepEnabled { get; init; }
    public required int SensorSleepSeconds { get; init; }
    public required byte SensorMode { get; init; }
    public required byte LiftOff { get; init; }
    public required bool LongDistance { get; init; }
}

public sealed record MouseStatus(bool Online, MouseBattery? Battery, MouseSettings? Settings, string? FirmwareVersion);

public interface ICompxMouse
{
    MouseSensor Sensor { get; }
    Task<bool> IsOnlineAsync();
    Task<MouseStatus> ReadStatusAsync();
    Task<MouseBattery?> ReadBatteryAsync();
    Task SetRateAndStagesAsync(int pollingHz, int stageCount, int activeStage);
    /// <summary>Writes DPI slots <c>2 * block</c> and <c>2 * block + 1</c>, which share one EEPROM block.</summary>
    Task SetStageBlockAsync(int block, RawDpi first, RawDpi second);
    Task SetFunctionAsync(int debounceMs, bool motionSync, int ledOffSeconds, bool angleSnapping, bool rippleControl);
    Task SetPerformanceAsync(bool sensorSleepEnabled, int sensorSleepSeconds, byte sensorMode);
    Task SetLiftOffAsync(byte height);
    Task SetLongDistanceAsync(bool enabled);
}

/// <summary>An ATK (or other Compx-based) mouse reached through its wireless dongle or cable.</summary>
public sealed class CompxMouse : Peripheral, ICompxMouse
{
    public const int StageSlots = 8;
    public const int StagesPerBlock = 2;
    static readonly ushort[] DpiBlocks = [Address.Dpi1, 20, 28, 36];

    readonly HidChannel _channel;
    AtkMouseModel? _model;

    CompxMouse(HidChannel channel, string id)
    {
        _channel = channel;
        Id = id;
    }

    public override string Id { get; }
    public override PeripheralKind Kind => PeripheralKind.Mouse;
    public override string Name => _model?.Name ?? _channel.Device.GetProductName();
    public override string Detail => $"ATK HUB protocol · {_channel.Device.GetProductName()}";
    public MouseSensor Sensor => _model?.Sensor ?? MouseSensor.Unknown;
    public bool IsReceiver => _channel.Device.GetProductName().Contains("dongle", StringComparison.OrdinalIgnoreCase);

    /// <summary>Compx devices expose the protocol on a vendor collection with 17-byte in/out reports.</summary>
    public static bool IsCandidate(HidDevice device) =>
        device.VendorID is 0x373B or 0x3554
        && device.GetMaxOutputReportLength() == ReportLength
        && device.GetMaxInputReportLength() == ReportLength;

    public static async Task<CompxMouse?> TryCreateAsync(HidDevice device, string id)
    {
        var channel = HidChannel.TryOpen(device);
        if (channel is null) return null;
        var mouse = new CompxMouse(channel, id);
        try
        {
            await mouse.IdentifyAsync();
            return mouse;
        }
        catch (Exception ex)
        {
            Log.Warn($"Compx probe failed on {device.DevicePath}: {ex.Message}");
            mouse.Dispose();
            return null;
        }
    }

    async Task<byte[]?> SendAsync(byte[] request, int timeoutMs = 800, int attempts = 2) =>
        await _channel.TransactAsync(request, reply => IsReplyTo(reply, request), timeoutMs, attempts);

    async Task<byte[]> RequireAsync(byte[] request)
        => await SendAsync(request) ?? throw new TimeoutException("Mouse did not respond (asleep or out of range?)");

    /// <summary>Asks the dongle which mouse is paired. Answered by the dongle itself, so it works while the mouse sleeps.</summary>
    async Task IdentifyAsync()
    {
        var nonce = new byte[4];
        Random.Shared.NextBytes(nonce);
        var reply = await SendAsync(Build(Command.Identify, 0, 8, nonce), 600, 3)
            ?? throw new TimeoutException("No reply to identify");
        var data = Data(reply);
        _model = AtkMouseCatalog.Find(data[4], data[5]);
        Log.Info($"Compx mouse cid={data[4]} mid={data[5]} -> {_model?.Name ?? "unknown model"}");
    }

    public async Task<bool> IsOnlineAsync()
    {
        if (!IsReceiver) return true;
        var reply = await SendAsync(Build(Command.GetWirelessOnline), 600, 2);
        return reply is not null && Data(reply)[0] == 1;
    }

    public async Task<MouseStatus> ReadStatusAsync()
    {
        if (!await IsOnlineAsync()) return new MouseStatus(false, null, null, null);

        var battery = await ReadBatteryAsync();
        if (battery is null) return new MouseStatus(false, null, null, null);

        var version = await SendAsync(Build(Command.GetMouseVersion));
        string? firmware = version is null ? null : $"{Data(version)[0]:x}.{Data(version)[1]:x2}";

        return new MouseStatus(true, battery, await ReadSettingsAsync(), firmware);
    }

    public async Task<MouseBattery?> ReadBatteryAsync()
    {
        var reply = await SendAsync(Build(Command.GetBattery));
        if (reply is null) return null;
        var data = Data(reply);
        return new MouseBattery(data[0], data[1] != 0);
    }

    async Task<byte[]> ReadEepromAsync(ushort address, byte length) =>
        Data(await RequireAsync(Build(Command.GetEeprom, address, length)))[..length].ToArray();

    public async Task<MouseSettings> ReadSettingsAsync()
    {
        var rate = await ReadEepromAsync(Address.ReportRate, 6);
        var stages = new List<RawDpi>(StageSlots);
        foreach (var block in DpiBlocks)
        {
            var d = await ReadEepromAsync(block, 8);
            stages.Add(new RawDpi(d[0], d[1], d[2]));
            stages.Add(new RawDpi(d[4], d[5], d[6]));
        }
        var function = await ReadEepromAsync(Address.Function, 10);
        var performance = await ReadEepromAsync(Address.Performance, 6);
        var liftOff = await ReadEepromAsync(Address.LiftOff, 2);
        var far = await SendAsync(Build(Command.GetFarDistance));

        return new MouseSettings
        {
            PollingHz = RateCodeToHz.GetValueOrDefault(rate[0], 1000),
            StageCount = Math.Clamp((int)rate[2], 1, StageSlots),
            ActiveStage = rate[4],
            Stages = stages,
            DebounceMs = function[0],
            MotionSync = function[2] != 0,
            LedOffSeconds = function[4] * 10,
            AngleSnapping = function[6] != 0,
            RippleControl = function[8] != 0,
            SensorSleepEnabled = performance[0] != 0,
            SensorSleepSeconds = performance[2] * 10,
            SensorMode = performance[4],
            LiftOff = liftOff[0],
            LongDistance = far is not null && Data(far)[0] != 0,
        };
    }

    async Task WriteAsync(byte[] request)
    {
        var reply = await RequireAsync(request);
        if (reply[2] != 0) Log.Warn($"Mouse write cmd={request[1]} addr={request[3] << 8 | request[4]} returned status {reply[2]}");
    }

    public Task SetRateAndStagesAsync(int pollingHz, int stageCount, int activeStage) =>
        WriteAsync(BuildPairedWrite(Address.ReportRate,
            HzToRateCode(pollingHz),
            (byte)Math.Clamp(stageCount, 1, StageSlots),
            (byte)Math.Clamp(activeStage, 0, StageSlots - 1)));

    /// <summary>Writes all 8 DPI slots, one EEPROM block at a time.</summary>
    public async Task SetStagesAsync(IReadOnlyList<RawDpi> stages)
    {
        if (stages.Count != StageSlots) throw new ArgumentException($"Exactly {StageSlots} stages required", nameof(stages));
        for (int block = 0; block < DpiBlocks.Length; block++)
            await SetStageBlockAsync(block, stages[block * StagesPerBlock], stages[block * StagesPerBlock + 1]);
    }

    public Task SetStageBlockAsync(int block, RawDpi first, RawDpi second)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(block);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(block, DpiBlocks.Length);
        var data = new byte[8];
        ReadOnlySpan<RawDpi> pair = [first, second];
        for (int k = 0; k < pair.Length; k++)
        {
            var s = pair[k];
            data[4 * k] = s.X;
            data[4 * k + 1] = s.Y;
            data[4 * k + 2] = s.Ex;
            data[4 * k + 3] = Check(s.X + s.Y + s.Ex);
        }
        return WriteAsync(Build(Command.SetEeprom, DpiBlocks[block], 8, data));
    }

    public Task SetFunctionAsync(int debounceMs, bool motionSync, int ledOffSeconds, bool angleSnapping, bool rippleControl) =>
        WriteAsync(BuildPairedWrite(Address.Function,
            (byte)Math.Clamp(debounceMs, 0, 255),
            (byte)(motionSync ? 1 : 0),
            (byte)Math.Clamp(ledOffSeconds / 10, 1, 255),
            (byte)(angleSnapping ? 1 : 0),
            (byte)(rippleControl ? 1 : 0)));

    public Task SetPerformanceAsync(bool sensorSleepEnabled, int sensorSleepSeconds, byte sensorMode) =>
        WriteAsync(BuildPairedWrite(Address.Performance,
            (byte)(sensorSleepEnabled ? 1 : 0),
            (byte)Math.Clamp(sensorSleepSeconds / 10, 1, 255),
            sensorMode));

    public Task SetLiftOffAsync(byte height) => WriteAsync(BuildPairedWrite(Address.LiftOff, height));

    public Task SetLongDistanceAsync(bool enabled)
    {
        var data = new byte[10];
        data[0] = (byte)(enabled ? 1 : 0);
        return WriteAsync(Build(Command.SetFarDistance, 0, 10, data));
    }

    public override void Dispose() => _channel.Dispose();
}
