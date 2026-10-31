using Microsoft.Extensions.Time.Testing;
using Periphery.Core.Mouse;
using Periphery.ViewModels;
using static Periphery.Core.Tests.ViewModels.Fakes;

namespace Periphery.Core.Tests.ViewModels;

public sealed class MouseViewModelTests : IDisposable
{
    static readonly int[] StageDpis = [400, 800, 1600, 3200, 6400, 400, 400, 400];

    readonly FakeTimeProvider _time = new();
    readonly FakeMouse _mouse;
    readonly MouseViewModel _vm;

    public MouseViewModelTests()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        _mouse = new(new MouseSettings
        {
            PollingHz = 1000,
            StageCount = 4,
            ActiveStage = 3,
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
        _vm = new(_mouse, _mouse, _time);
        _ = _vm.LoadAsync();
    }

    public void Dispose() => _mouse.Dispose();

    void Wait(int ms) => _time.Advance(TimeSpan.FromMilliseconds(ms));

    void SetStageDpi(int index, int dpi) => _vm.Set("stageDpi", Json(new { index, dpi }));

    static int? Dpi(RawDpi raw) => CompxDpi.Decode(FakeMouse.TestSensor, raw)?.X;

    [Fact]
    public void A_stage_dpi_snaps_to_the_sensor_step_and_is_written_once()
    {
        SetStageDpi(1, 1234);

        Assert.Equal(1250, _vm.Stages[1].Dpi);
        Wait(399);
        Assert.Empty(_mouse.StageWrites);
        Wait(1);
        var (block, first, second) = Assert.Single(_mouse.StageWrites);
        Assert.Equal(0, block);
        Assert.Equal([400, 1250], [Dpi(first), Dpi(second)]);
    }

    [Fact]
    public void A_stage_edit_writes_only_the_block_holding_that_stage()
    {
        SetStageDpi(3, 6400);
        Wait(400);

        var (block, first, second) = Assert.Single(_mouse.StageWrites);
        Assert.Equal(1, block);
        Assert.Equal([1600, 6400], [Dpi(first), Dpi(second)]);
    }

    [Fact]
    public void A_failed_block_write_keeps_the_edits_that_landed_in_other_blocks()
    {
        _mouse.Results.Succeed();
        _mouse.Results.Fail();
        SetStageDpi(1, 1250);
        Wait(200);
        SetStageDpi(3, 6400);
        Wait(200);
        Wait(200);

        Assert.Equal(2, _mouse.StageWrites.Count);
        Assert.Equal(1250, _vm.Stages[1].Dpi);
        Assert.Equal(3200, _vm.Stages[3].Dpi);
        Assert.StartsWith("Couldn't apply DPI", _vm.Status);
    }

    [Fact]
    public void A_failed_dpi_write_shows_the_previous_dpi()
    {
        _mouse.Results.Fail();
        SetStageDpi(1, 1250);
        Wait(400);

        Assert.Equal(800, _vm.Stages[1].Dpi);
        Assert.StartsWith("Couldn't apply DPI", _vm.Status);
    }

    [Fact]
    public void Fewer_stages_than_the_active_one_moves_it_to_the_last_stage()
    {
        _vm.Set("stageCount", Json(2));

        Assert.Equal(1, _vm.ActiveStage);
        Assert.Equal(2, _vm.Stages.Count);
        Assert.True(_vm.Stages[1].IsActive);
        Assert.NotEmpty(_mouse.RateWrites);
        Assert.All(_mouse.RateWrites, write => Assert.Equal((1000, 2, 1), write));
    }

    [Fact]
    public void A_failed_stage_count_write_restores_the_stages()
    {
        _mouse.Results.Fail();
        _mouse.Results.Fail();
        _vm.Set("stageCount", Json(2));

        Assert.Equal(4, _vm.StageCount);
        Assert.Equal(4, _vm.Stages.Count);
        Assert.Equal(3, _vm.ActiveStage);
    }
}
