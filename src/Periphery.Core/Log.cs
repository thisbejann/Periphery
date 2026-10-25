namespace Periphery.Core;

/// <summary>
/// Tiny append-only file logger at %LOCALAPPDATA%\Periphery\periphery.log.
/// PERIPHERY_DATA_DIR replaces that folder, so tests keep their fake devices out of the real log.
/// </summary>
public static class Log
{
    static readonly object Gate = new();
    static readonly string FilePath;

    static Log()
    {
        var dir = Environment.GetEnvironmentVariable("PERIPHERY_DATA_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Periphery");
        Directory.CreateDirectory(dir);
        FilePath = Path.Combine(dir, "periphery.log");
        try
        {
            if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 2_000_000) File.Delete(FilePath);
        }
        catch (IOException) { }
    }

    public static string LogFilePath => FilePath;

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : $"{message}: {ex}");

    static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
        System.Diagnostics.Debug.WriteLine(line);
        lock (Gate)
        {
            try { File.AppendAllText(FilePath, line + Environment.NewLine); }
            catch (IOException) { }
        }
    }
}
