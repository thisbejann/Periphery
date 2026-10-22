using System.Globalization;
using System.Text.Json;
using Periphery.Core;
using Periphery.Core.Mouse;

// The ATK mouse sleeps after a few idle seconds and only wakes when physically moved, so
// "restore what you changed" can't be done on demand. This waits for it instead.
//
//   mouse-state save <file>                  wait for the mouse, write its settings to <file>
//   mouse-state restore <file> [--hours N]   wait (default 3 h) for the mouse, write <file> back, re-read and compare
if (args.Length < 2 || args[0] is not ("save" or "restore"))
{
    Console.Error.WriteLine("usage: mouse-state save|restore <file> [--hours N]");
    return 2;
}

var file = args[1];
var hours = args.Length > 3 && args[2] == "--hours" ? double.Parse(args[3], CultureInfo.InvariantCulture) : 3;
var deadline = DateTime.Now.AddHours(hours);
var indented = new JsonSerializerOptions { WriteIndented = true };
using var manager = new DeviceManager();

while (DateTime.Now < deadline)
{
    await manager.RescanAsync();
    if (manager.Devices.OfType<CompxMouse>().FirstOrDefault() is { } mouse && await mouse.IsOnlineAsync())
    {
        try
        {
            if (args[0] == "save")
            {
                var current = await mouse.ReadSettingsAsync();
                File.WriteAllText(file, JsonSerializer.Serialize(current, indented));
                Console.WriteLine($"saved {current}");
                return 0;
            }

            var s = JsonSerializer.Deserialize<MouseSettings>(File.ReadAllText(file))!;
            await mouse.SetStagesAsync(s.Stages);
            await mouse.SetRateAndStagesAsync(s.PollingHz, s.StageCount, s.ActiveStage);
            await mouse.SetFunctionAsync(s.DebounceMs, s.MotionSync, s.LedOffSeconds, s.AngleSnapping, s.RippleControl);
            await mouse.SetPerformanceAsync(s.SensorSleepEnabled, s.SensorSleepSeconds, s.SensorMode);
            await mouse.SetLiftOffAsync(s.LiftOff);
            await mouse.SetLongDistanceAsync(s.LongDistance);
            var after = await mouse.ReadSettingsAsync();
            bool same = s with { Stages = [] } == after with { Stages = [] } && s.Stages.SequenceEqual(after.Stages);
            Console.WriteLine($"{DateTime.Now:T} restore {(same ? "OK, matches snapshot" : $"MISMATCH\n  want {s}\n  have {after}")}");
            return same ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{DateTime.Now:T} retrying: {ex.Message}");
        }
    }
    await Task.Delay(3000);
}
Console.WriteLine("gave up: the mouse never woke up (move it, then run again)");
return 1;
