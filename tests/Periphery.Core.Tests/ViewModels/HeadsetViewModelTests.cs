using Microsoft.Extensions.Time.Testing;
using Periphery.Core.Headset;
using Periphery.ViewModels;
using static Periphery.Core.Tests.ViewModels.Fakes;

namespace Periphery.Core.Tests.ViewModels;

public sealed class HeadsetViewModelTests : IDisposable
{
    readonly FakeTimeProvider _time = new();
    readonly FakeHeadset _headset = new();
    readonly HeadsetViewModel _vm;

    public HeadsetViewModelTests()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        _vm = new(_headset, _time);
        _ = _vm.LoadAsync();
    }

    public void Dispose() => _headset.Dispose();

    void Wait(int ms) => _time.Advance(TimeSpan.FromMilliseconds(ms));

    void MoveBand(int index, int gain) => _vm.Set("band", Json(new { index, gain }));

    [Fact]
    public void Band_moves_within_the_debounce_send_one_write_with_the_last_gain()
    {
        MoveBand(0, 3);
        Wait(100);
        MoveBand(0, 5);
        Wait(119);
        Assert.Empty(_headset.EqWrites);

        Wait(1);
        Assert.Equal([(0, 5)], _headset.EqWrites);
    }

    [Fact]
    public void Changes_while_loading_are_applied_and_written_once_it_finishes()
    {
        var eq = new TaskCompletionSource<int[]>();
        _headset.Eq = eq.Task;
        _ = _vm.LoadAsync();

        MoveBand(0, 4);
        _vm.Set("effect", Json(new { index = 0, on = true }));
        Assert.Empty(_headset.ToggleWrites);
        eq.SetResult(Gains(6));
        Wait(1000);

        Assert.Equal(4, _vm.Bands[0].Gain);
        Assert.True(_vm.SoundEffects[0].IsOn);
        Assert.Equal([(0, 4)], _headset.EqWrites);
        Assert.Equal([(_vm.SoundEffects[0].Toggle.Property, true)], _headset.ToggleWrites);
    }

    [Fact]
    public void A_reload_waits_for_a_debounced_write_to_be_sent()
    {
        MoveBand(0, 4);
        int reads = _headset.EqReads;
        _ = _vm.LoadAsync();
        Assert.Equal(reads, _headset.EqReads);

        _headset.Eq = Task.FromResult(Gains(4));
        Wait(120);

        Assert.Equal([(0, 4)], _headset.EqWrites);
        Assert.Equal(reads + 1, _headset.EqReads);
        Assert.Equal(4, _vm.Bands[0].Gain);
    }

    [Fact]
    public void A_reload_during_an_in_flight_write_reads_the_device_after_it_lands()
    {
        var write = _headset.Results.Hold();
        MoveBand(0, 4);
        Wait(120);
        int reads = _headset.EqReads;

        _ = _vm.LoadAsync();
        Assert.Equal(4, _vm.Bands[0].Gain);
        Assert.Equal(reads, _headset.EqReads);

        _headset.Eq = Task.FromResult(Gains(4));
        write.SetResult();

        Assert.Equal(reads + 1, _headset.EqReads);
        Assert.Equal(4, _vm.Bands[0].Gain);
    }

    [Fact]
    public void A_reload_keeps_the_couldnt_apply_line()
    {
        _headset.Results.Fail();
        MoveBand(0, 4);
        Wait(120);
        Assert.StartsWith("Couldn't apply EQ band", _vm.Status);

        _ = _vm.LoadAsync();

        Assert.StartsWith("Couldn't apply EQ band", _vm.Status);
    }

    [Fact]
    public void A_reload_clears_the_previous_load_failure()
    {
        _headset.Eq = Task.FromException<int[]>(new TimeoutException("no reply"));
        _ = _vm.LoadAsync();
        Assert.Equal("no reply", _vm.Status);

        _headset.Eq = Task.FromResult(Gains(0));
        _ = _vm.LoadAsync();

        Assert.Null(_vm.Status);
    }

    static int[] Gains(int first) => [first, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    [Fact]
    public void A_preset_sets_its_bands_and_turns_the_eq_on()
    {
        _vm.Set("eqPreset", Json("Bass boost"));
        Wait(120);

        Assert.Equal("Bass boost", _vm.EqPreset?.Label);
        Assert.Equal([(0, 6), (1, 5), (2, 4), (3, 2)], _headset.EqWrites.Order());
        Assert.Equal([(CMediaHeadset.EqEnabled, true)], _headset.ToggleWrites);
    }

    [Fact]
    public void Moving_a_band_off_the_preset_clears_it()
    {
        _vm.Set("eqPreset", Json("Bass boost"));
        MoveBand(1, 5);
        Assert.Equal("Bass boost", _vm.EqPreset?.Label);

        MoveBand(1, 0);
        Assert.Null(_vm.EqPreset);
    }

    [Fact]
    public void Each_band_rolls_back_on_its_own()
    {
        _headset.Results.Fail();
        MoveBand(0, 4);
        Wait(60);
        MoveBand(1, 7);
        Wait(60);
        Assert.Equal([(0, 4)], _headset.EqWrites);
        Wait(60);

        Assert.Equal(0, _vm.Bands[0].Gain);
        Assert.Equal(7, _vm.Bands[1].Gain);
        Assert.StartsWith("Couldn't apply EQ band", _vm.Status);
    }

    [Fact]
    public void A_failed_drag_rolls_the_band_back_to_where_it_started()
    {
        _headset.Results.Fail();
        MoveBand(0, 3);
        Wait(50);
        MoveBand(0, 5);
        Wait(50);
        MoveBand(0, 7);
        Wait(120);

        Assert.Equal([(0, 7)], _headset.EqWrites);
        Assert.Equal(0, _vm.Bands[0].Gain);
    }

    [Fact]
    public void A_newer_write_of_the_same_band_covers_a_failed_one()
    {
        var first = _headset.Results.Hold();
        MoveBand(0, 4);
        Wait(120);
        MoveBand(0, 6);
        Wait(120);
        first.SetException(new TimeoutException("asleep"));

        Assert.Equal(6, _vm.Bands[0].Gain);
        Assert.Null(_vm.Status);
    }
}
