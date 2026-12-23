using HidSharp;

namespace Periphery.Core.Keyboard;

/// <summary>
/// Relays <see cref="Ry5088Protocol"/> frames to a ry5088 keyboard through its Rongyuan 8K dongle (38EE:0000,
/// interface MI_02). Of its own it sends only F7, F6 0A and FC.
/// </summary>
public sealed class Ry5088Dongle : IDisposable
{
    const int VendorId = 0x38EE, ProductId = 0x0000;
    const uint VendorUsage = 0xFFFF_0002;
    const int FeatureLength = Ry5088Protocol.FrameLength + 1;

    const byte Status = 0xF7, Address = 0xF6, AddressKeyboard = 0x0A, Fetch = 0xFC;
    const int Polls = 5, PollIntervalMs = 100, Attempts = 3, SettleMs = 10;

    readonly HidStream _stream;
    readonly Lock _gate = new();

    Ry5088Dongle(HidStream stream) => _stream = stream;

    public static Ry5088Dongle? TryOpen(HidDevice device)
    {
        try
        {
            return device.TryOpen(out HidStream stream) ? new Ry5088Dongle(stream) : null;
        }
        catch (Exception ex)
        {
            Log.Warn($"Open failed for {device.DevicePath}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Whether this is the dongle's vendor interface, the one that relays to the keyboard.</summary>
    public static bool IsCandidate(HidDevice device)
    {
        if (device.VendorID != VendorId || device.ProductID != ProductId) return false;
        try
        {
            return device.GetMaxFeatureReportLength() == FeatureLength
                && device.GetReportDescriptor().DeviceItems.Any(item => item.Usages.GetAllValues().Contains(VendorUsage));
        }
        catch
        {
            return false;
        }
    }

    public Ry5088DongleStatus ReadStatus()
    {
        lock (_gate)
        {
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                if (Ry5088Protocol.ParseStatus(Exchange([Status])) is { } status) return status;
                Thread.Sleep(PollIntervalMs);
            }
        }
        throw new TimeoutException("No status reply from the ry5088 dongle");
    }

    /// <summary>Relays the read <paramref name="cmd"/> to the keyboard and returns its 64-byte reply.</summary>
    public byte[] Query(byte cmd)
    {
        var frame = Ry5088Protocol.Frame(cmd);
        lock (_gate)
        {
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                if (!PollStatus(s => s.CanSend)) continue;
                Send([Address, AddressKeyboard]);
                Send(frame);
                if (!PollStatus(s => s.ReplyReady)) continue;
                var reply = Exchange([Fetch]);
                if (Ry5088Protocol.Echoes(reply, cmd)) return reply;
            }
        }
        throw new TimeoutException($"No reply to 0x{cmd:X2} from the ry5088 dongle");
    }

    /// <summary>Relays a write. The keyboard doesn't confirm it, so read the value back.</summary>
    public void Write(byte[] frame)
    {
        lock (_gate)
        {
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                if (!PollStatus(s => s.CanSend)) continue;
                Send([Address, AddressKeyboard]);
                Send(frame);
                return;
            }
        }
        throw new TimeoutException("The ry5088 dongle can't reach the keyboard");
    }

    bool PollStatus(Func<Ry5088DongleStatus, bool> ready)
    {
        for (int i = 0; i < Polls; i++)
        {
            if (Ry5088Protocol.ParseStatus(Exchange([Status])) is { } status && ready(status)) return true;
            Thread.Sleep(PollIntervalMs);
        }
        return false;
    }

    byte[] Exchange(ReadOnlySpan<byte> payload)
    {
        Send(payload);
        var buffer = new byte[FeatureLength];
        _stream.GetFeature(buffer);
        return buffer[1..];
    }

    /// <summary>Sets feature report 0 and gives the dongle the 10 ms Akko Cloud waits before reading.</summary>
    void Send(ReadOnlySpan<byte> payload)
    {
        var buffer = new byte[FeatureLength];
        payload.CopyTo(buffer.AsSpan(1));
        _stream.SetFeature(buffer);
        Thread.Sleep(SettleMs);
    }

    public void Dispose() => _stream.Dispose();
}
