using System.Text.Json;
using Periphery.Core.Devices;
using Periphery.Core.Headset;
using Periphery.Core.Keyboard;
using Periphery.Core.Mouse;

namespace Periphery.Core.Tests.ViewModels;

static class Fakes
{
    public static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
}

sealed class WriteResults
{
    readonly Queue<Task> _next = [];

    public TaskCompletionSource Hold()
    {
        var write = new TaskCompletionSource();
        _next.Enqueue(write.Task);
        return write;
    }

    public void Succeed() => _next.Enqueue(Task.CompletedTask);

    public void Fail() => _next.Enqueue(Task.FromException(new TimeoutException("asleep")));

    public Task Next() => _next.TryDequeue(out var write) ? write : Task.CompletedTask;
}

sealed class FakeMouse(MouseSettings settings) : Peripheral, ICompxMouse
{
    public const MouseSensor TestSensor = MouseSensor.PAW3395;
    static readonly int[] TestStages = [400, 800, 1600, 3200, 6400, 400, 400, 400];

    public static MouseSettings TestSettings(int debounceMs = 2, int ledOffSeconds = 60) => new()
    {
        PollingHz = 1000,
        StageCount = 4,
        ActiveStage = 1,
        Stages = [.. TestStages.Select(dpi => CompxDpi.Encode(TestSensor, dpi))],
        DebounceMs = debounceMs,
        MotionSync = false,
        LedOffSeconds = ledOffSeconds,
        AngleSnapping = false,
        RippleControl = false,
        SensorSleepEnabled = true,
        SensorSleepSeconds = 60,
        SensorMode = 0,
        LiftOff = 1,
        LongDistance = false,
    };


    public WriteResults Results { get; } = new();
    public List<(int Block, RawDpi First, RawDpi Second)> StageWrites { get; } = [];
    public List<(int Hz, int Count, int Active)> RateWrites { get; } = [];

    public override string Id => "mouse";
    public override PeripheralKind Kind => PeripheralKind.Mouse;
    public override string Name => "Test mouse";
    public override string Detail => "";
    public MouseSensor Sensor { get; init; } = TestSensor;
    public bool Online { get; init; } = true;
    public MouseBattery? Battery { get; init; }

    public Task<bool> IsOnlineAsync() => Task.FromResult(true);
    public Task<MouseStatus> ReadStatusAsync() => Task.FromResult(new MouseStatus(Online, Battery, Online ? settings : null, "1.0"));
    public Task<MouseBattery?> ReadBatteryAsync() => Task.FromResult<MouseBattery?>(null);

    public Task SetRateAndStagesAsync(int pollingHz, int stageCount, int activeStage)
    {
        RateWrites.Add((pollingHz, stageCount, activeStage));
        return Results.Next();
    }

    public Task SetStageBlockAsync(int block, RawDpi first, RawDpi second)
    {
        StageWrites.Add((block, first, second));
        return Results.Next();
    }

    public Task SetFunctionAsync(int debounceMs, bool motionSync, int ledOffSeconds, bool angleSnapping, bool rippleControl) => Results.Next();
    public Task SetPerformanceAsync(bool sensorSleepEnabled, int sensorSleepSeconds, byte sensorMode) => Results.Next();
    public Task SetLiftOffAsync(byte height) => Results.Next();
    public Task SetLongDistanceAsync(bool enabled) => Results.Next();
    public override void Dispose() { }
}

sealed class FakeKeyboard(EvisionConfig config) : Peripheral, IEvisionKeyboard
{
    public WriteResults Results { get; } = new();
    public List<EvisionConfig> Writes { get; } = [];

    public override string Id => "keyboard";
    public override PeripheralKind Kind => PeripheralKind.Keyboard;
    public override string Name => "Test keyboard";
    public override string Detail => "";

    /// <summary>Returned by the next read instead of the config, e.g. a read that fails.</summary>
    public Task<EvisionConfig>? NextRead { get; set; }

    public Task<EvisionConfig> ReadConfigAsync()
    {
        var read = NextRead ?? Task.FromResult(config.Clone());
        NextRead = null;
        return read;
    }

    public Task WriteConfigAsync(EvisionConfig config)
    {
        Writes.Add(config.Clone());
        return Results.Next();
    }

    public override void Dispose() { }
}

sealed class FakeAkkoKeyboard : Peripheral, IRongyuanKeyboard
{
    public static readonly Ry5088Identity Identity = new(3800, 0x0511, false);

    public RongyuanStatus Status { get; set; } = new(true, 71, Ry5088Paired.Keyboard, Identity);

    public override string Id => "akko";
    public override PeripheralKind Kind => PeripheralKind.Keyboard;
    public override string Name => "Test Akko";
    public override string Detail => "";

    public Task<RongyuanStatus> ReadStatusAsync() => Task.FromResult(Status);

    public Ry5088Lighting Lighting { get; set; } = new(Effect: 1, Speed: 0, Brightness: 4, Option: 0, ColorMode: 8, Rgb: (0x36, 0x53, 0xAB));
    public WriteResults Results { get; } = new();
    public List<Ry5088Lighting> LightingWrites { get; } = [];

    public Task<Ry5088Lighting> ReadLightingAsync() => Task.FromResult(Lighting);

    public Task WriteLightingAsync(Ry5088Lighting lighting)
    {
        LightingWrites.Add(lighting);
        return Results.Next();
    }

    public Ry5088Sleep Sleep { get; set; } = new(120, 120, 780, 780);
    public List<int> PollingWrites { get; } = [];
    public List<Ry5088Sleep> SleepWrites { get; } = [];

    public Task<int?> ReadPollingHzAsync() => Task.FromResult<int?>(8000);
    public bool SleepReadTimesOut { get; set; }
    public Task<Ry5088Sleep> ReadSleepAsync() =>
        SleepReadTimesOut ? Task.FromException<Ry5088Sleep>(new TimeoutException("no reply")) : Task.FromResult(Sleep);

    public Task WritePollingHzAsync(int hz)
    {
        PollingWrites.Add(hz);
        return Results.Next();
    }

    public Task WriteSleepAsync(Ry5088Sleep sleep)
    {
        SleepWrites.Add(sleep);
        return Results.Next();
    }

    public override void Dispose() { }
}

sealed class FakeHeadset(EndpointInfo? speaker = null, EndpointInfo? mic = null) : AudioHeadset("Test headset", speaker, mic, ""), ICMediaHeadset
{
    public HeadsetBattery? Battery { get; set; }
    public override bool HasBattery => Battery is not null;
    public override Task<HeadsetBattery>? ReadBatteryAsync() => Battery is { } battery ? Task.FromResult(battery) : null;

    public WriteResults Results { get; } = new();
    public List<(int Band, int Db)> EqWrites { get; } = [];
    public List<(string Property, bool On)> ToggleWrites { get; } = [];
    public Task<int[]> Eq { get; set; } = Task.FromResult(new int[CMediaHeadset.EqBands]);

    public Task<bool?> GetToggleAsync(string property, CMediaTarget target) => Task.FromResult<bool?>(false);
    public int EqReads { get; private set; }

    public Task<int[]> GetEqAsync()
    {
        EqReads++;
        return Eq;
    }

    public Task SetToggleAsync(string property, CMediaTarget target, bool enabled)
    {
        ToggleWrites.Add((property, enabled));
        return Results.Next();
    }

    public Task SetEqBandAsync(int band, int db)
    {
        EqWrites.Add((band, db));
        return Results.Next();
    }
}
