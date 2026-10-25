namespace Periphery.Core.Mouse;

/// <summary>The lift-off levels ATK HUB offers per sensor, as the byte stored at EEPROM address 10.</summary>
public static class CompxLiftOff
{
    public static IReadOnlyList<(byte Value, string Label)> Levels(MouseSensor sensor) => sensor switch
    {
        // ATK HUB's SilenceHeightUltimate slider: 0.7–1.7 mm in 0.1 mm steps, stored as 1–11.
        MouseSensor.PAW3950Ultra => [.. Enumerable.Range(1, 11).Select(n => ((byte)n, $"{(n + 6) / 10}.{(n + 6) % 10} mm"))],
        MouseSensor.PAW3950 => [(3, "0.7 mm"), (1, "1 mm"), (2, "2 mm")],
        _ => [(1, "1 mm"), (2, "2 mm")],
    };
}
