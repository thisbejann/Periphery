using HidSharp;
using Periphery.Core.Hid;

namespace Periphery.Core.Headset;

public enum HeadsetPower { Off, OnBattery, Charging, Charged }

/// <summary>What the dongle reports about its headset. <see cref="Percent"/> is null while the headset is off.</summary>
public sealed record HeadsetBattery(HeadsetPower Power, int? Percent)
{
    public static readonly HeadsetBattery Off = new(HeadsetPower.Off, null);
    public bool IsOn => Power != HeadsetPower.Off;
}

/// <summary>
/// The 2.4 GHz dongle of an MCHOSE headset, which answers for the headset over a vendor HID collection
/// (MCHOSE HUB's web UI, function <c>q7t</c>): output report 0x55 <c>[0x65, 1]</c> is answered by input
/// report 0x55 <c>[0x65, level, state]</c>. No answer means the headset is off or out of range.
/// </summary>
public sealed class McHoseDongle : IDisposable
{
    public const byte ReportId = 0x55;
    const byte BatteryCommand = 0x65;
    // State byte; 2 is on battery.
    const byte StateCharging = 3, StateCharged = 4, StateAsleep = 26;

    /// <summary>MCHOSE headset dongles: VID 10525 / PID 14429 in MCHOSE HUB's device list (V9 PRO, S9 PRO, G9 Pro).</summary>
    static readonly (int Vid, int Pid)[] Dongles = [(0x291D, 0x385D)];

    readonly HidChannel _channel;

    McHoseDongle(HidChannel channel) => _channel = channel;

    public string ProductName => _channel.Device.GetProductName();

    /// <summary>Opens the dongle's battery collection (the one with input report 0x55), or null if none is plugged in.</summary>
    public static McHoseDongle? TryOpen()
    {
        foreach (var device in DeviceList.Local.GetHidDevices())
        {
            if (!Dongles.Contains((device.VendorID, device.ProductID)) || !HasInputReport(device, ReportId)) continue;
            if (HidChannel.TryOpen(device) is { } channel) return new McHoseDongle(channel);
        }
        return null;
    }

    static bool HasInputReport(HidDevice device, byte id)
    {
        try
        {
            return device.GetMaxOutputReportLength() > 3 && device.GetReportDescriptor().InputReports.Any(r => r.ReportID == id);
        }
        catch
        {
            // Some of the dongle's collections have descriptors HidSharp can't reconstruct; they aren't this one.
            return false;
        }
    }

    public async Task<HeadsetBattery> ReadBatteryAsync()
    {
        var request = new byte[_channel.Device.GetMaxOutputReportLength()];
        request[0] = ReportId;
        request[1] = BatteryCommand;
        request[2] = 1;
        var reply = await _channel.TransactAsync(request, IsBatteryReply);
        return reply is null ? HeadsetBattery.Off : ParseBattery(reply);
    }

    static bool IsBatteryReply(byte[] reply) => reply.Length >= 4 && reply[0] == ReportId && reply[1] == BatteryCommand;

    /// <summary>Decodes a battery reply (byte 0 = report id). Unknown states are taken as on battery, as MCHOSE HUB does.</summary>
    public static HeadsetBattery ParseBattery(byte[] reply)
    {
        if (!IsBatteryReply(reply)) throw new ArgumentException("Not a battery reply", nameof(reply));
        var power = reply[3] switch
        {
            StateAsleep => HeadsetPower.Off,
            StateCharging => HeadsetPower.Charging,
            StateCharged => HeadsetPower.Charged,
            _ => HeadsetPower.OnBattery,
        };
        return power == HeadsetPower.Off ? HeadsetBattery.Off : new(power, Math.Clamp((int)reply[2], 0, 100));
    }

    public void Dispose() => _channel.Dispose();
}
