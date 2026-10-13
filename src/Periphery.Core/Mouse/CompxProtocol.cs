namespace Periphery.Core.Mouse;

/// <summary>
/// Compx wireless-mouse protocol as used by ATK HUB (recovered from ATK HUB 3.1.4, controller "fft").
///
/// Output/input report id 8, 16-byte payload:
///   [0] command  [1] status  [2..3] EEPROM address (big endian)  [4] data length
///   [5..14] data  [15] checksum = 0x55 - (8 + sum(payload[0..14]))
/// Values stored in EEPROM are followed by a check byte (0x55 - value).
/// </summary>
public static class CompxProtocol
{
    public const byte ReportId = 8;
    public const int ReportLength = 17; // report id + 16 payload bytes
    public const int DataOffset = 6;    // index of payload[5] inside a full report buffer

    public static class Command
    {
        public const byte Identify = 1;          // "DownLoadData": echoes cid/mid of the paired mouse
        public const byte GetWirelessOnline = 3;
        public const byte GetBattery = 4;
        public const byte SetEeprom = 7;
        public const byte GetEeprom = 8;
        public const byte ReportStatus = 10;     // unsolicited: dpi/rate/profile/battery changed
        public const byte GetMouseVersion = 18;
        public const byte SetFarDistance = 22;
        public const byte GetFarDistance = 23;
        public const byte GetDongleVersion = 29;
    }

    public static class Address
    {
        public const ushort ReportRate = 0;      // [rate, chk, stageCount, chk, activeStage, chk]
        public const ushort LiftOff = 10;        // [height, chk]
        public const ushort Dpi1 = 12;           // 4 blocks of 2 stages x [x, y, ex, chk]
        public const ushort DpiColor1 = 44;
        public const ushort Function = 169;      // [debounce, motionSync, ledOff/10, linear, ripple] each + chk
        public const ushort Performance = 181;   // [sensorSleepEnabled, sensorSleep/10, sensorMode] each + chk
        public const ushort SensorAngle = 189;   // [angle, angleEnabled] each + chk
    }

    /// <summary>EEPROM report-rate codes.</summary>
    public static readonly IReadOnlyDictionary<byte, int> RateCodeToHz = new Dictionary<byte, int>
    {
        [8] = 125, [4] = 250, [2] = 500, [1] = 1000, [16] = 2000, [32] = 4000, [64] = 8000,
    };

    public static byte HzToRateCode(int hz) =>
        RateCodeToHz.FirstOrDefault(kv => kv.Value == hz).Key is var code && code != 0
            ? code
            : throw new ArgumentOutOfRangeException(nameof(hz), hz, "Unsupported polling rate");

    public static byte Check(int value) => (byte)((0x55 - value) & 0xFF);

    public static byte[] Build(byte command, ushort address = 0, byte length = 0, ReadOnlySpan<byte> data = default)
    {
        if (data.Length > 10) throw new ArgumentException("Payload data is limited to 10 bytes", nameof(data));
        var report = new byte[ReportLength];
        report[0] = ReportId;
        report[1] = command;
        report[3] = (byte)(address >> 8);
        report[4] = (byte)address;
        report[5] = length;
        data.CopyTo(report.AsSpan(DataOffset));
        int sum = ReportId;
        for (int i = 1; i <= 15; i++) sum += report[i];
        report[16] = Check(sum);
        return report;
    }

    /// <summary>Builds a SetEEPROM write where each value is followed by its check byte.</summary>
    public static byte[] BuildPairedWrite(ushort address, params byte[] values)
    {
        var data = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
        {
            data[2 * i] = values[i];
            data[2 * i + 1] = Check(values[i]);
        }
        return Build(Command.SetEeprom, address, (byte)data.Length, data);
    }

    public static bool IsReplyTo(byte[] reply, byte[] request) =>
        reply.Length >= ReportLength
        && reply[0] == ReportId
        && reply[1] == request[1]
        && (request[1] is not (Command.GetEeprom or Command.SetEeprom) || (reply[3] == request[3] && reply[4] == request[4]));

    public static ReadOnlySpan<byte> Data(byte[] reply) => reply.AsSpan(DataOffset, 10);
}
