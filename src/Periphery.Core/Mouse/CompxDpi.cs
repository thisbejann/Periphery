namespace Periphery.Core.Mouse;

public enum MouseSensor { Unknown, PAW3950Ultra, PAW3950, PAW3395Ultra, PAW3395, PAW3395SE, XHeroAI3311, PAW3311, PAW3320 }

/// <summary>A DPI stage as stored on the mouse: low bytes for X/Y plus an extension byte.</summary>
public readonly record struct RawDpi(byte X, byte Y, byte Ex);

/// <summary>
/// DPI encodings recovered from ATK HUB (functions Rmn/Umn). Each sensor family packs
/// a 10-bit step count across the low byte and two bits of the extension byte.
/// </summary>
public static class CompxDpi
{
    const int HighBase = 10050;   // first DPI of the 50-step range on PAW3950 Ultra
    const int HighStart = 10000;  // above this the 3950 Ultra switches from 10-DPI to 50-DPI steps
    const int DoubleStart = 30000;

    public static bool CanEncode(MouseSensor sensor) =>
        sensor is MouseSensor.PAW3950Ultra or MouseSensor.PAW3950 or MouseSensor.PAW3395Ultra or MouseSensor.PAW3395;

    public static (int Min, int Max) Range(MouseSensor sensor) => sensor switch
    {
        MouseSensor.PAW3950Ultra => (10, 42000),
        MouseSensor.PAW3950 => (50, 36000),
        MouseSensor.PAW3395Ultra or MouseSensor.PAW3395 => (100, 30000),
        _ => (100, 30000),
    };

    /// <summary>Rounds a requested DPI to the nearest value the sensor encoding can represent.</summary>
    public static int Snap(MouseSensor sensor, int dpi)
    {
        var (min, max) = Range(sensor);
        dpi = Math.Clamp(dpi, min, max);
        if (sensor == MouseSensor.PAW3950Ultra)
        {
            if (dpi <= HighStart) return RoundTo(dpi, 10);
            if (dpi <= DoubleStart) return Math.Max(HighBase, HighBase + RoundTo(dpi - HighBase, 50));
            return RoundTo(dpi, 100);
        }
        return dpi <= DoubleStart ? Math.Max(50, RoundTo(dpi, 50)) : RoundTo(dpi, 100);
    }

    public static RawDpi Encode(MouseSensor sensor, int dpi) => Encode(sensor, dpi, dpi);

    public static RawDpi Encode(MouseSensor sensor, int xDpi, int yDpi)
    {
        xDpi = Snap(sensor, xDpi);
        yDpi = Snap(sensor, yDpi);
        switch (sensor)
        {
            case MouseSensor.PAW3950Ultra:
            {
                int rx = UltraSteps(xDpi), ry = UltraSteps(yDpi);
                int ex = ((ry >> 8) & 3) << 6 | ((rx >> 8) & 3) << 2;
                if (xDpi > HighStart) { ex |= 2; if (xDpi > DoubleStart) ex |= 1; }
                if (yDpi > HighStart) { ex |= 32; if (yDpi > DoubleStart) ex |= 16; }
                return new RawDpi((byte)rx, (byte)ry, (byte)ex);
            }
            case MouseSensor.PAW3950 or MouseSensor.PAW3395Ultra or MouseSensor.PAW3395:
            {
                int rx = xDpi / (xDpi <= DoubleStart ? 50 : 100) - 1;
                int ry = yDpi / (yDpi <= DoubleStart ? 50 : 100) - 1;
                int ex = ((ry >> 8) & 3) << 6 | ((rx >> 8) & 3) << 2;
                if (xDpi > DoubleStart) ex |= 1;
                if (yDpi > DoubleStart) ex |= 16;
                return new RawDpi((byte)rx, (byte)ry, (byte)ex);
            }
            default:
                throw new NotSupportedException($"DPI encoding for {sensor} is not implemented");
        }
    }

    /// <summary>Decodes to (x, y) DPI, or null when the sensor's encoding is unknown.</summary>
    public static (int X, int Y)? Decode(MouseSensor sensor, RawDpi raw)
    {
        switch (sensor)
        {
            case MouseSensor.PAW3950Ultra:
            {
                int ox = raw.X | ((raw.Ex & 0x0C) >> 2) << 8;
                int oy = raw.Y | ((raw.Ex & 0xC0) >> 6) << 8;
                int x = (raw.Ex & 2) != 0 ? 50 * ox + HighBase : 10 * (ox + 1);
                int y = (raw.Ex & 32) != 0 ? 50 * oy + HighBase : 10 * (oy + 1);
                if ((raw.Ex & 1) != 0) x *= 2;
                if ((raw.Ex & 16) != 0) y *= 2;
                return (x, y);
            }
            case MouseSensor.PAW3950 or MouseSensor.PAW3395Ultra or MouseSensor.PAW3395:
            {
                int x = 50 * (1 + (raw.X | ((raw.Ex & 0x0C) >> 2) << 8));
                int y = 50 * (1 + (raw.Y | ((raw.Ex & 0xC0) >> 6) << 8));
                if ((raw.Ex & 1) != 0) x *= 2;
                if ((raw.Ex & 16) != 0) y *= 2;
                return (x, y);
            }
            default:
                return null;
        }
    }

    static int UltraSteps(int dpi) => dpi <= HighStart
        ? dpi / 10 - 1
        : dpi <= DoubleStart ? (dpi - HighBase) / 50 : (dpi / 2 - HighBase) / 50;

    static int RoundTo(int value, int step) => (int)Math.Round(value / (double)step, MidpointRounding.AwayFromZero) * step;
}
