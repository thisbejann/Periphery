using Microsoft.Extensions.Time.Testing;
using Periphery.Core.Keyboard;
using Periphery.ViewModels;
using static Periphery.Core.Tests.ViewModels.Fakes;

namespace Periphery.Core.Tests.ViewModels;

public sealed class AkkoKeyboardViewModelTests : IDisposable
{
    static readonly RongyuanStatus Asleep = new(false, 0, Ry5088Paired.Keyboard, null);

    readonly FakeTimeProvider _time = new();
    readonly FakeAkkoKeyboard _keyboard = new();
    readonly AkkoKeyboardViewModel _vm;

    public AkkoKeyboardViewModelTests()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        _vm = new(_keyboard, _keyboard, _time);
    }

    public void Dispose() => _keyboard.Dispose();

    void Wait(int ms) => _time.Advance(TimeSpan.FromMilliseconds(ms));

    [Fact]
    public async Task A_brightness_drag_sends_one_block_and_keeps_the_rest()
    {
        await _vm.LoadAsync();

        _vm.Set("brightness", Json(1));
        _vm.Set("brightness", Json(2));
        Wait(250);

        Assert.Equal(_keyboard.Lighting with { Brightness = 2 }, Assert.Single(_keyboard.LightingWrites));
    }

    [Fact]
    public async Task Speed_is_offered_only_by_effects_that_have_one()
    {
        await _vm.LoadAsync();
        Assert.DoesNotContain("\"speed\"", Snapshot());

        _vm.Set("effect", Json(2));
        Assert.Contains("\"speed\"", Snapshot());
        _vm.Set("speed", Json(3));
        Wait(250);

        Assert.Equal(_keyboard.Lighting with { Effect = 2, Speed = 3 }, _keyboard.LightingWrites[^1]);

        string Snapshot() => System.Text.Json.JsonSerializer.Serialize(_vm.Snapshot());
    }

    [Fact]
    public async Task Choosing_wave_picks_a_direction_it_has()
    {
        await _vm.LoadAsync();

        _vm.Set("effect", Json(4));

        Assert.Equal(_keyboard.Lighting with { Effect = 4, Option = 2 }, Assert.Single(_keyboard.LightingWrites));
    }

    [Fact]
    public async Task An_effect_only_akko_cloud_can_run_is_rejected()
    {
        await _vm.LoadAsync();

        Assert.Throws<InvalidOperationException>(() => _vm.Set("effect", Json(21)));
        Assert.Empty(_keyboard.LightingWrites);
    }

    [Fact]
    public async Task Picking_white_ends_the_rainbow_and_is_sent_the_way_akko_cloud_stores_it()
    {
        _keyboard.Lighting = _keyboard.Lighting with { ColorMode = Ry5088Lighting.Rainbow };
        await _vm.LoadAsync();

        _vm.Set("color", Json("#FFFFFF"));
        Wait(250);

        var write = Assert.Single(_keyboard.LightingWrites);
        Assert.Equal((Ry5088Lighting.FixedColor, ((byte)0xFA, (byte)0xFF, (byte)0xFA)), (write.ColorMode, write.Rgb));
        Assert.Equal("#FFFFFF", _vm.Lighting!.ColorHex);
    }

    [Fact]
    public async Task A_failed_write_restores_only_its_own_setting()
    {
        await _vm.LoadAsync();
        var effect = _keyboard.Results.Hold();

        _vm.Set("effect", Json(2));
        _vm.Set("brightness", Json(1));
        effect.SetException(new TimeoutException("asleep"));

        Assert.Equal(_keyboard.Lighting with { Brightness = 1 }, _vm.Lighting);
        Assert.StartsWith("Couldn't apply lighting effect", _vm.Status);

        Wait(250);
        Assert.Equal(_keyboard.Lighting with { Brightness = 1 }, _keyboard.LightingWrites[^1]);
    }

    [Fact]
    public async Task Changing_the_sleep_time_leaves_the_bluetooth_and_deep_sleep_times_alone()
    {
        _keyboard.Sleep = new(180, 120, 780, 900);
        await _vm.LoadAsync();

        _vm.Set("sleep", Json(600));

        Assert.Equal(new Ry5088Sleep(180, 600, 780, 900), Assert.Single(_keyboard.SleepWrites));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7200)]
    [InlineData(59)]
    [InlineData(61)]
    public async Task A_sleep_time_that_is_not_offered_is_rejected(int seconds)
    {
        await _vm.LoadAsync();

        Assert.Throws<InvalidOperationException>(() => _vm.Set("sleep", Json(seconds)));
        Assert.Empty(_keyboard.SleepWrites);
    }

    [Fact]
    public async Task A_sleep_read_that_times_out_hides_only_the_sleep_control_until_the_next_refresh()
    {
        _keyboard.SleepReadTimesOut = true;
        await _vm.LoadAsync();

        Assert.Equal("71% · Always on", _vm.Summary);
        Assert.Equal(8000, _vm.PollingHz);
        Assert.Null(_vm.Status);
        Assert.Null(_vm.Sleep);

        _keyboard.SleepReadTimesOut = false;
        await _vm.RefreshStatusAsync();

        Assert.Equal(_keyboard.Sleep, _vm.Sleep);
    }

    [Fact]
    public async Task A_failed_polling_write_shows_the_old_rate_again()
    {
        await _vm.LoadAsync();
        _keyboard.Results.Fail();

        _vm.Set("polling", Json(1000));

        Assert.Equal([1000], _keyboard.PollingWrites);
        Assert.Equal(8000, _vm.PollingHz);
        Assert.StartsWith("Couldn't apply polling rate", _vm.Status);
    }

    [Fact]
    public async Task The_badge_and_summary_show_the_battery()
    {
        await _vm.LoadAsync();

        Assert.Equal("71%", _vm.Badge);
        Assert.Equal("71% · Always on", _vm.Summary);
    }

    [Fact]
    public async Task Falling_asleep_shows_as_asleep_on_the_next_refresh()
    {
        await _vm.LoadAsync();
        _keyboard.Status = Asleep;

        await _vm.RefreshStatusAsync();

        Assert.Equal("asleep", _vm.Badge);
        Assert.Equal("Asleep", _vm.Summary);
    }

    [Fact]
    public async Task Waking_announces_the_name_only_the_keyboard_knows()
    {
        _keyboard.Status = Asleep;
        await _vm.LoadAsync();
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _keyboard.Status = new(true, 40, Ry5088Paired.Keyboard, FakeAkkoKeyboard.Identity);

        await _vm.RefreshStatusAsync();

        Assert.Contains(nameof(DeviceViewModel.Name), changed);
        Assert.Equal("40%", _vm.Badge);
    }
}
