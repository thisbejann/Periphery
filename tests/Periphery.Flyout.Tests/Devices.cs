using Microsoft.Extensions.Time.Testing;
using Periphery.Core.Headset;
using Periphery.Core.Keyboard;
using Periphery.Core.Mouse;
using Periphery.Core.Tests.ViewModels;
using Periphery.ViewModels;

namespace Periphery.Flyout.Tests;

/// <summary>
/// Loaded view models over the fake devices, so the page gets the snapshots the app would send. The clock never
/// advances, so debounced writes (volume, EQ bands) are never sent.
/// </summary>
sealed class Devices : IDisposable
{
    static readonly int[] StageDpis = [400, 800, 1600, 3200, 6400, 400, 400, 400];

    readonly FakeTimeProvider _time = new();
    readonly FakeMouse _mouse = new(new MouseSettings
    {
        PollingHz = 1000,
        StageCount = 4,
        ActiveStage = 1,
        Stages = [.. StageDpis.Select(dpi => CompxDpi.Encode(FakeMouse.TestSensor, dpi))],
        DebounceMs = 2,
        MotionSync = false,
        LedOffSeconds = 60,
        AngleSnapping = false,
        RippleControl = false,
        SensorSleepEnabled = true,
        SensorSleepSeconds = 60,
        SensorMode = 0,
        LiftOff = 1,
        LongDistance = false,
    });
    readonly FakeKeyboard _keyboard;
    // Endpoint ids no audio device has: reads find nothing and writes fail, so no real volume changes.
    readonly FakeHeadset _headset = new(
        new EndpointInfo("{test-speaker}", "Speakers (Test headset)", false),
        new EndpointInfo("{test-mic}", "Microphone (Test headset)", true));

    Devices()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        var config = new EvisionConfig(new byte[EvisionProtocol.DataLength]);
        config[EvisionConfig.LedMode] = 6;
        config[EvisionConfig.Brightness] = 2;
        _keyboard = new(config);
        Mouse = new(_mouse, _mouse, _time);
        Keyboard = new(_keyboard, _keyboard, _time);
        Headset = new(_headset, _time);
    }

    public MouseViewModel Mouse { get; }
    public KeyboardViewModel Keyboard { get; }
    public HeadsetViewModel Headset { get; }
    public DeviceViewModel[] All => [Headset, Keyboard, Mouse];

    public DeviceViewModel this[string kind] => All.Single(d => d.Kind.ToString().Equals(kind, StringComparison.OrdinalIgnoreCase));

    /// <param name="eqGains">The headset's EQ band gains; the default is all zero, the Flat preset.</param>
    public static async Task<Devices> LoadAsync(int[]? eqGains = null)
    {
        var devices = new Devices();
        if (eqGains is not null) devices._headset.Eq = Task.FromResult(eqGains);
        foreach (var device in devices.All) await device.LoadAsync();
        return devices;
    }

    public void Dispose()
    {
        _mouse.Dispose();
        _keyboard.Dispose();
        _headset.Dispose();
    }
}
