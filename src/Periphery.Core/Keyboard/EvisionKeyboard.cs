using HidSharp;
using Periphery.Core.Devices;
using Periphery.Core.Hid;
using static Periphery.Core.Keyboard.EvisionProtocol;

namespace Periphery.Core.Keyboard;

/// <summary>What the app reads from and writes to an EVision keyboard.</summary>
public interface IEvisionKeyboard
{
    Task<EvisionConfig> ReadConfigAsync();
    Task WriteConfigAsync(EvisionConfig config);
}

/// <summary>A keyboard built on an EVision controller (wired mode).</summary>
public sealed class EvisionKeyboard : Peripheral, IEvisionKeyboard
{
    /// <summary>
    /// The effects ATK HUB offers for EVision boards (its full list: 1–20 and 29); numbering is firmware specific.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, string> KnownEffects = new Dictionary<int, string>
    {
        [1] = "Go with the flow", [2] = "Clouds", [3] = "Mountain", [4] = "Judgment", [5] = "Breathing",
        [6] = "Static", [7] = "Snow", [8] = "Ripples", [9] = "Run", [10] = "Surging", [11] = "Flower",
        [12] = "Moon", [13] = "Swing", [14] = "Flow", [15] = "Rain", [16] = "Both", [17] = "Unity",
        [18] = "Speed passion", [19] = "Custom", [20] = "Off", [29] = "Music rhythm",
    };

    readonly HidChannel _channel;
    ushort _requestCode;

    EvisionKeyboard(HidChannel channel, string id)
    {
        _channel = channel;
        Id = id;
    }

    public override string Id { get; }
    public override PeripheralKind Kind => PeripheralKind.Keyboard;
    public override string Name
    {
        get
        {
            var device = _channel.Device;
            var product = device.GetProductName();
            return KeyboardCatalog.Find(device.VendorID, device.ProductID, product) ?? product;
        }
    }
    public override string Detail => "EVision protocol · wired";

    public static bool IsCandidate(HidDevice device)
    {
        if (device.GetMaxOutputReportLength() != PayloadLength + 1) return false;
        try
        {
            return device.GetReportDescriptor().DeviceItems
                .Any(item => item.Usages.GetAllValues().Contains((uint)VendorUsagePage << 16 | VendorUsage));
        }
        catch
        {
            return false;
        }
    }

    public static async Task<EvisionKeyboard?> TryCreateAsync(HidDevice device, string id)
    {
        var channel = HidChannel.TryOpen(device);
        if (channel is null) return null;
        var keyboard = new EvisionKeyboard(channel, id);
        try
        {
            await keyboard.ReadConfigAsync();
            return keyboard;
        }
        catch (Exception ex)
        {
            Log.Warn($"EVision probe failed on {device.DevicePath}: {ex.Message}");
            keyboard.Dispose();
            return null;
        }
    }

    async Task<byte[]> SendAsync(byte command, byte length, ushort offset, byte[]? data = null)
    {
        _requestCode = (ushort)(_requestCode % ushort.MaxValue + 1);
        var request = Build(_requestCode, command, length, offset, data);
        var reply = await _channel.TransactAsync(request, r => IsReplyTo(r, request), 1000, 2)
            ?? throw new TimeoutException("Keyboard did not respond");
        if (IsError(reply)) throw new IOException($"Keyboard rejected command {command}");
        return reply;
    }

    public async Task<EvisionConfig> ReadConfigAsync()
        => new(Data(await SendAsync(Command.GetKeyboardFunction, DataLength, 0)));

    public Task WriteConfigAsync(EvisionConfig config)
        => SendAsync(Command.WriteKeyboardFunction, DataLength, 0, config.ToWriteData());

    public override void Dispose() => _channel.Dispose();
}
