namespace Periphery.Core.Keyboard;

[Flags]
public enum Ry5088Paired : byte { None = 0, Keyboard = 1, Mouse = 2 }

public sealed record Ry5088DongleStatus(bool ReplyReady, Ry5088Paired Paired, bool KeyboardOnline, int KeyboardBattery, bool CanSend, bool RfBoot);

public sealed record Ry5088Identity(uint DeviceId, ushort Firmware, bool InBootloader);

public sealed record Ry5088Lighting(byte Effect, int Speed, int Brightness, byte Option, byte ColorMode, (byte R, byte G, byte B) Rgb)
{
    public string EffectName => Effect < Ry5088Protocol.EffectNames.Length ? Ry5088Protocol.EffectNames[Effect] : $"unknown({Effect})";

    /// <summary>The colour modes of the 5075 V5 HE TMR's model class; other ry5088 classes swap the two.</summary>
    public const byte Rainbow = 7, FixedColor = 8;

    /// <summary>
    /// The colour the keys show. Mode 8 uses <see cref="Rgb"/>, 7 is rainbow, 0–6 pick a preset.
    /// These values are those of the 5075 V5 HE TMR's model class; other ry5088 classes swap 7 and 8.
    /// </summary>
    public string ShownColor => ColorMode switch
    {
        FixedColor => ColorHex,
        Rainbow => "rainbow",
        < Rainbow => $"preset {ColorHex}",
        _ => $"mode {ColorMode}",
    };

    /// <summary>The colour as #RRGGBB. Under a rainbow it is the last fixed one, which the keyboard keeps.</summary>
    public string ColorHex => ColorMode < Rainbow ? Presets[ColorMode]
        : Rgb == StoredWhite ? "#FFFFFF"
        : $"#{Rgb.R:X2}{Rgb.G:X2}{Rgb.B:X2}";

    /// <summary>Akko Cloud stores white as this greener one and shows it as white.</summary>
    static readonly (byte, byte, byte) StoredWhite = (0xFA, 0xFF, 0xFA);

    public Ry5088Lighting WithColor((byte R, byte G, byte B) rgb) =>
        this with { ColorMode = FixedColor, Rgb = rgb == (0xFF, 0xFF, 0xFF) ? StoredWhite : rgb };

    /// <summary>Switches the effect, moving <see cref="Option"/> to one the new effect has.</summary>
    public Ry5088Lighting WithEffect(Ry5088Effect effect) =>
        this with { Effect = effect.Id, Option = effect.Options.Contains(Option) ? Option : effect.Options[0] };

    static readonly string[] Presets = ["#FF0000", "#00FF00", "#0000FF", "#FF5500", "#7700FF", "#FFFF00", "#FFFFFF"];
}

/// <summary>An effect the keyboard offers. <paramref name="Options"/> are its valid directions or patterns; [0] when it has none.</summary>
public sealed record Ry5088Effect(byte Id, bool HasSpeed, bool HasColor, params IReadOnlyList<byte> Options)
{
    public string Name => Ry5088Protocol.EffectNames[Id];
}

/// <summary>Seconds.</summary>
public sealed record Ry5088Sleep(int BluetoothSleep, int WirelessSleep, int BluetoothDeepSleep, int WirelessDeepSleep);

/// <summary>
/// Rongyuan ry5088 keyboard protocol, recovered from Akko Cloud Driver v4 (docs/protocols.md).
/// Requests and replies are 64 bytes on feature report 0; a reply echoes its command in byte 0.
/// </summary>
public static class Ry5088Protocol
{
    public const int FrameLength = 64;
    /// <summary>Brightness and speed run from 0 to this.</summary>
    public const int MaxLevel = 4;
    public const int MinSleepSeconds = 60, MaxSleepSeconds = 3600;

    public static class Command
    {
        public const byte GetUsbVersion = 0x8F;
        public const byte GetRfVersion = 0x80;
        public const byte GetLedParam = 0x87;
        public const byte GetReport = 0x83;
        public const byte GetSleepTime = 0x91;
        public const byte SetLedParam = 0x07;
        public const byte SetReport = 0x03;
        public const byte SetSleepTime = 0x11;
    }

    /// <summary>The only commands <see cref="Frame"/> builds. Each write has its own builder, which checks its values.</summary>
    public static readonly IReadOnlySet<byte> Reads = new HashSet<byte>
    {
        Command.GetUsbVersion, Command.GetRfVersion, Command.GetLedParam, Command.GetReport, Command.GetSleepTime,
    };

    /// <summary>Akko Cloud's LightList, indexed by <see cref="Ry5088Lighting.Effect"/>.</summary>
    public static readonly string[] EffectNames =
    [
        "Off", "Always on", "Breath", "Neon", "Wave", "Ripple", "Raindrop", "Snake", "Press action",
        "Converge", "Sine wave", "Kaleidoscope", "Line wave", "User picture", "Laser", "Circle wave",
        "Dazzling", "Rain down", "Meteor", "Press action off", "Music 3", "Screen colour", "Music 2",
        "Train", "Fireworks", "User colour",
    ];

    /// <summary>
    /// The effects Akko Cloud offers for the 5075 V5 HE TMR (its light layout "ge"), in its order, after Off.
    /// Left out are the ones that need Akko Cloud running or a picture drawn there: User picture, Music 2 and Screen colour.
    /// </summary>
    public static readonly IReadOnlyList<Ry5088Effect> OfferedEffects =
    [
        new(0, false, false, 0), new(1, false, true, 0), new(2, true, true, 0), new(18, true, true, 0),
        new(5, true, true, 0), new(23, true, true, 0), new(17, true, true, 0), new(9, true, true, 0),
        new(7, true, true, 0, 1), new(3, true, false, 0), new(4, true, true, 2, 3), new(6, true, true, 0),
        new(8, true, true, 0), new(10, true, true, 0), new(11, true, true, 0, 1), new(12, true, true, 0),
        new(14, true, true, 0), new(15, true, true, 0, 1), new(16, true, true, 0), new(19, true, true, 0),
        new(24, true, true, 0, 1),
    ];

    /// <summary>Polling codes of 0x83 reply byte 2, as Hz.</summary>
    public static readonly IReadOnlyList<int> PollingHz = [8000, 4000, 2000, 1000, 500, 250, 125];

    /// <summary>Builds a read request with the "Bit7" checksum. Throws for anything outside <see cref="Reads"/>.</summary>
    public static byte[] Frame(byte cmd)
    {
        if (!Reads.Contains(cmd)) throw new ArgumentOutOfRangeException(nameof(cmd), $"0x{cmd:X2} is not a ry5088 read");
        var frame = new byte[FrameLength];
        frame[0] = cmd;
        frame[7] = (byte)(0xFF - cmd);
        return frame;
    }

    /// <summary>
    /// Builds the 0x07 lighting write, which sends the whole block and carries the "Bit8" checksum.
    /// Throws for values the keyboard doesn't have, so a misread block can't be written back.
    /// </summary>
    public static byte[] LightingFrame(Ry5088Lighting lighting)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lighting.Effect, EffectNames.Length);
        ArgumentOutOfRangeException.ThrowIfNegative(lighting.Speed);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lighting.Speed, MaxLevel);
        ArgumentOutOfRangeException.ThrowIfNegative(lighting.Brightness);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lighting.Brightness, MaxLevel);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lighting.Option, 0x0F);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lighting.ColorMode, Ry5088Lighting.FixedColor);
        var frame = new byte[FrameLength];
        frame[0] = Command.SetLedParam;
        frame[1] = lighting.Effect;
        frame[2] = (byte)(MaxLevel - lighting.Speed);
        frame[3] = (byte)lighting.Brightness;
        frame[4] = (byte)(lighting.Option << 4 | lighting.ColorMode);
        (frame[5], frame[6], frame[7]) = lighting.Rgb;
        frame[8] = Checksum(frame.AsSpan(0, 8));
        return frame;
    }

    /// <summary>Builds the 0x03 polling-rate write. Throws for a rate the keyboard has no code for.</summary>
    public static byte[] PollingFrame(int hz)
    {
        int code = PollingHz.ToList().IndexOf(hz);
        if (code < 0) throw new ArgumentOutOfRangeException(nameof(hz), $"{hz} Hz is not a ry5088 polling rate");
        var frame = new byte[FrameLength];
        frame[0] = Command.SetReport;
        frame[2] = (byte)code;
        frame[7] = Checksum(frame.AsSpan(0, 7));
        return frame;
    }

    /// <summary>
    /// Builds the 0x11 sleep write, which sends all four times. Throws outside the 1–60 minutes
    /// Akko Cloud offers, so a misread block can't be written back.
    /// </summary>
    public static byte[] SleepFrame(Ry5088Sleep sleep)
    {
        var frame = new byte[FrameLength];
        frame[0] = Command.SetSleepTime;
        int offset = 8;
        foreach (int seconds in (int[])[sleep.BluetoothSleep, sleep.WirelessSleep, sleep.BluetoothDeepSleep, sleep.WirelessDeepSleep])
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(seconds, MinSleepSeconds, nameof(sleep));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(seconds, MaxSleepSeconds, nameof(sleep));
            BitConverter.TryWriteBytes(frame.AsSpan(offset, 2), (ushort)seconds);
            offset += 2;
        }
        frame[7] = Checksum(frame.AsSpan(0, 7));
        return frame;
    }

    static byte Checksum(ReadOnlySpan<byte> bytes)
    {
        int sum = 0;
        foreach (var b in bytes) sum += b;
        return (byte)(0xFF - (sum & 0xFF));
    }

    /// <summary>
    /// Parses the dongle's F7 status. Its reply has no echo, so another program's relayed reply can arrive in its
    /// place; anything whose flag bytes aren't 0/1 (or whose paired byte isn't 0–3) is rejected as null.
    /// </summary>
    public static Ry5088DongleStatus? ParseStatus(ReadOnlySpan<byte> reply)
    {
        if (reply.Length < FrameLength || reply[0] > 1 || reply[5] > 1 || reply[6] > 3 || reply[8] > 1) return null;
        var paired = (Ry5088Paired)reply[6];
        bool keyboard = paired.HasFlag(Ry5088Paired.Keyboard);
        return new(
            ReplyReady: reply[0] == 1,
            Paired: paired,
            KeyboardOnline: keyboard && reply[3] == 0,
            KeyboardBattery: keyboard ? reply[1] : 0,
            CanSend: reply[5] == 1,
            RfBoot: reply[8] == 1);
    }

    public static Ry5088Identity? ParseIdentity(ReadOnlySpan<byte> reply) =>
        Echoes(reply, Command.GetUsbVersion)
            ? new(BitConverter.ToUInt32(reply[1..5]), BitConverter.ToUInt16(reply[7..9]), reply[9] == 1)
            : null;

    /// <summary>RF firmware; 0 means the keyboard reports none.</summary>
    public static ushort? ParseRfVersion(ReadOnlySpan<byte> reply) =>
        Echoes(reply, Command.GetRfVersion) ? BitConverter.ToUInt16(reply[1..3]) : null;

    public static Ry5088Lighting? ParseLighting(ReadOnlySpan<byte> reply) =>
        Echoes(reply, Command.GetLedParam)
            ? new(reply[1], MaxLevel - reply[2], reply[3], (byte)(reply[4] >> 4), (byte)(reply[4] & 0x0F), (reply[5], reply[6], reply[7]))
            : null;

    public static int? ParsePollingHz(ReadOnlySpan<byte> reply) =>
        Echoes(reply, Command.GetReport) && reply[2] < PollingHz.Count ? PollingHz[reply[2]] : null;

    public static Ry5088Sleep? ParseSleep(ReadOnlySpan<byte> reply) =>
        Echoes(reply, Command.GetSleepTime)
            ? new(BitConverter.ToUInt16(reply[8..10]), BitConverter.ToUInt16(reply[10..12]), BitConverter.ToUInt16(reply[12..14]), BitConverter.ToUInt16(reply[14..16]))
            : null;

    public static bool Echoes(ReadOnlySpan<byte> reply, byte cmd) => reply.Length >= FrameLength && reply[0] == cmd;
}
