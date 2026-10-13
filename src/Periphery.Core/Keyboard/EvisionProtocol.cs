namespace Periphery.Core.Keyboard;

/// <summary>
/// EVision keyboard protocol (wired), recovered from ATK HUB 3.1.4 controller "_it".
///
/// Report id 4 on the vendor collection (usage page 0xFF1C, usage 0x92), 63-byte payload:
///   [0..1] request code (LE, echoed in the reply)  [2] command  [3] data length
///   [4..5] data offset (LE)  [6] reserved  [7..62] data (56 bytes)
/// A reply with command byte 0xFF signals an error.
/// </summary>
public static class EvisionProtocol
{
    public const byte ReportId = 4;
    public const int PayloadLength = 63;
    public const int DataOffset = 7;
    public const int DataLength = 56;
    public const ushort VendorUsagePage = 0xFF1C;
    public const ushort VendorUsage = 0x92;

    public static class Command
    {
        public const byte GetKeyboardInfo = 3;
        public const byte GetKeyboardFunction = 5;
        public const byte WriteKeyboardFunction = 6;
    }

    /// <summary>Builds a full report (report id first) for the given request code.</summary>
    public static byte[] Build(ushort requestCode, byte command, byte length, ushort offset, ReadOnlySpan<byte> data = default)
    {
        if (data.Length > DataLength) throw new ArgumentException("Data exceeds 56 bytes", nameof(data));
        var report = new byte[PayloadLength + 1];
        report[0] = ReportId;
        report[1] = (byte)requestCode;
        report[2] = (byte)(requestCode >> 8);
        report[3] = command;
        report[4] = length;
        report[5] = (byte)offset;
        report[6] = (byte)(offset >> 8);
        data.CopyTo(report.AsSpan(1 + DataOffset));
        return report;
    }

    public static bool IsReplyTo(byte[] reply, byte[] request) =>
        reply.Length > 1 + DataOffset && reply[0] == ReportId && reply[1] == request[1] && reply[2] == request[2];

    public static bool IsError(byte[] reply) => reply[3] == 0xFF;

    public static byte[] Data(byte[] reply) => reply.AsSpan(1 + DataOffset, Math.Min(DataLength, reply.Length - 1 - DataOffset)).ToArray();
}

/// <summary>
/// The 56-byte "keyboard function" block. Offsets follow ATK HUB's evisionConfig layout;
/// unknown bytes are preserved verbatim on write.
/// </summary>
public sealed class EvisionConfig
{
    public const int LedMode = 1, Brightness = 2, Speed = 3, Direction = 4, Colorful = 5,
        Red = 6, Green = 7, Blue = 8, WasdSwap = 19, WinLock = 21, PollingRate = 22;
    /// <summary>ATK always clears this byte before writing the block back.</summary>
    const int ClearedOnWrite = 44;

    readonly byte[] _bytes;

    public EvisionConfig(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < EvisionProtocol.DataLength) throw new ArgumentException("Config block must be 56 bytes", nameof(bytes));
        _bytes = bytes[..EvisionProtocol.DataLength].ToArray();
    }

    public byte this[int offset]
    {
        get => _bytes[offset];
        set => _bytes[offset] = value;
    }

    public EvisionConfig Clone() => new(_bytes);

    public byte[] ToWriteData()
    {
        var copy = (byte[])_bytes.Clone();
        copy[ClearedOnWrite] = 0;
        return copy;
    }

    /// <summary>Polling byte 0..3 maps to 1000/500/250/125 Hz (ATK shows index 3 - value).</summary>
    public static readonly int[] PollingHz = [1000, 500, 250, 125];
}
