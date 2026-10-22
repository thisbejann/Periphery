using System.IO;
using System.Text.Json;
using Periphery.Core;

namespace Periphery.App;

/// <summary>
/// Flyout preferences, kept in %LOCALAPPDATA%\Periphery\settings.json next to the log. "Start with
/// Windows" isn't here: the Run key in <see cref="StartupRegistration"/> is its only record.
/// </summary>
public sealed record AppSettings
{
    public static readonly IReadOnlyList<string> ViewModes = ["3d", "iso", "strip"];
    public static readonly IReadOnlyList<string> FpsCaps = ["60", "30", "demand"];

    public string ViewMode { get; init; } = "3d";
    /// <summary>Frame cap for the 3D desk: "60", "30", or "demand" (draw only when something changes).</summary>
    public string Fps { get; init; } = "60";
    /// <summary>Status cards over the desk on the home view.</summary>
    public bool Labels { get; init; } = true;
    /// <summary>Jump the camera instead of flying it.</summary>
    public bool ReduceMotion { get; init; }

    static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Log.LogFilePath)!, "settings.json");
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new();
            var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new();
            var defaults = new AppSettings();
            return loaded with
            {
                ViewMode = ViewModes.Contains(loaded.ViewMode) ? loaded.ViewMode : defaults.ViewMode,
                Fps = FpsCaps.Contains(loaded.Fps) ? loaded.Fps : defaults.Fps,
            };
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            Log.Warn($"Couldn't read settings, using defaults: {ex.Message}");
            return new();
        }
    }

    /// <summary>Writes a temp file and swaps it in, so a crash mid-write can't leave half a file.</summary>
    public void Save()
    {
        try
        {
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (IOException ex)
        {
            Log.Warn($"Couldn't save settings: {ex.Message}");
        }
    }
}
