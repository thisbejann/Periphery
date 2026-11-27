namespace Periphery.Core.Keyboard;

public sealed record Ry5088DongleStatus(bool ReplyReady, int KeyboardBattery, bool KeyboardOnline, bool CanSend, byte Paired, bool RfBoot);

public sealed record Ry5088Identity(uint DeviceId, ushort Firmware, bool InBootloader);

public sealed record Ry5088Lighting(byte Effect, int Speed, int Brightness, byte Option, byte ColourMode, (byte R, byte G, byte B) Rgb);

/// <summary>Seconds.</summary>
public sealed record Ry5088Sleep(int BluetoothSleep, int WirelessSleep, int BluetoothDeepSleep, int WirelessDeepSleep);

/// <summary>
/// Rongyuan ry5088 keyboard protocol, recovered from Akko Cloud Driver v4 (docs/protocols.md).
/// Requests and replies are 64 bytes on feature report 0; a reply echoes its command in byte 0.
/// </summary>
public static class Ry5088Protocol
{
    public const int FrameLength = 64;

    public static class Command
    {
        public const byte GetUsbVersion = 0x8F;
        public const byte GetRfVersion = 0x80;
        public const byte GetLedParam = 0x87;
        public const byte GetReport = 0x83;
        public const byte GetSleepTime = 0x91;
        public const byte GetProfile = 0x84;
        public const byte GetKbOption = 0x89;
    }

    /// <summary>The only commands <see cref="Frame"/> builds. Every write is one of these with bit 7 cleared.</summary>
    public static readonly IReadOnlySet<byte> Reads = new HashSet<byte>
    {
        Command.GetUsbVersion, Command.GetRfVersion, Command.GetLedParam, Command.GetReport,
        Command.GetSleepTime, Command.GetProfile, Command.GetKbOption,
    };

    /// <summary>Akko Cloud's LightList, indexed by <see cref="Ry5088Lighting.Effect"/>.</summary>
    public static readonly string[] EffectNames =
    [
        "Off", "Always on", "Breath", "Neon", "Wave", "Ripple", "Raindrop", "Snake", "Press action",
        "Converge", "Sine wave", "Kaleidoscope", "Line wave", "User picture", "Laser", "Circle wave",
        "Dazzling", "Rain down", "Meteor", "Press action off", "Music 3", "Screen colour", "Music 2",
        "Train", "Fireworks", "User colour",
    ];

    /// <summary>Polling codes of 0x83 reply byte 2, as Hz.</summary>
    static readonly int[] PollingHz = [8000, 4000, 2000, 1000, 500, 250, 125];

    /// <summary>Builds a read request with the "Bit7" checksum. Throws for anything outside <see cref="Reads"/>.</summary>
    public static byte[] Frame(byte cmd)
    {
        if (!Reads.Contains(cmd)) throw new ArgumentOutOfRangeException(nameof(cmd), $"0x{cmd:X2} is not a ry5088 read");
        var frame = new byte[FrameLength];
        frame[0] = cmd;
        frame[7] = (byte)(0xFF - cmd);
        return frame;
    }

    public static Ry5088DongleStatus ParseStatus(ReadOnlySpan<byte> reply) => new(
        ReplyReady: reply[0] == 1,
        KeyboardBattery: reply[1],
        KeyboardOnline: reply[3] == 0,
        CanSend: reply[5] == 1,
        Paired: reply[6],
        RfBoot: reply[8] == 1);

    public static Ry5088Identity? ParseIdentity(ReadOnlySpan<byte> reply) =>
        Echoes(reply, Command.GetUsbVersion)
            ? new(BitConverter.ToUInt32(reply[1..5]), BitConverter.ToUInt16(reply[7..9]), reply[9] == 1)
            : null;

    public static Ry5088Lighting? ParseLighting(ReadOnlySpan<byte> reply) =>
        Echoes(reply, Command.GetLedParam)
            ? new(reply[1], 4 - reply[2], reply[3], (byte)(reply[4] >> 4), (byte)(reply[4] & 0x0F), (reply[5], reply[6], reply[7]))
            : null;

    public static int? ParsePollingHz(ReadOnlySpan<byte> reply) =>
        Echoes(reply, Command.GetReport) && reply[2] < PollingHz.Length ? PollingHz[reply[2]] : null;

    public static Ry5088Sleep? ParseSleep(ReadOnlySpan<byte> reply) =>
        Echoes(reply, Command.GetSleepTime)
            ? new(BitConverter.ToUInt16(reply[8..10]), BitConverter.ToUInt16(reply[10..12]), BitConverter.ToUInt16(reply[12..14]), BitConverter.ToUInt16(reply[14..16]))
            : null;

    public static bool Echoes(ReadOnlySpan<byte> reply, byte cmd) => reply.Length >= FrameLength && reply[0] == cmd;
}
