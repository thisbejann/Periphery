using Microsoft.Extensions.Time.Testing;
using Periphery.Core.Keyboard;
using Periphery.ViewModels;
using static Periphery.Core.Keyboard.EvisionConfig;
using static Periphery.Core.Tests.ViewModels.Fakes;

namespace Periphery.Core.Tests.ViewModels;

public sealed class KeyboardViewModelTests : IDisposable
{
    readonly FakeTimeProvider _time = new();
    readonly FakeKeyboard _keyboard;
    readonly KeyboardViewModel _vm;

    public KeyboardViewModelTests()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        var config = new EvisionConfig(new byte[EvisionProtocol.DataLength]);
        config[LedMode] = 6;
        config[Brightness] = 2;
        _keyboard = new(config);
        _vm = new(_keyboard, _keyboard, _time);
        _ = _vm.LoadAsync();
    }

    public void Dispose() => _keyboard.Dispose();

    void Wait(int ms) => _time.Advance(TimeSpan.FromMilliseconds(ms));

    [Fact]
    public void Changes_made_during_a_failed_first_load_are_dropped()
    {
        using var keyboard = new FakeKeyboard(new EvisionConfig(new byte[EvisionProtocol.DataLength]));
        var read = new TaskCompletionSource<EvisionConfig>();
        keyboard.NextRead = read.Task;
        var vm = new KeyboardViewModel(keyboard, keyboard, _time);
        _ = vm.LoadAsync();

        vm.Set("brightness", Json(3));
        read.SetException(new TimeoutException("no reply"));
        Wait(1000);

        Assert.Equal(0, vm.Brightness);
        Assert.Empty(keyboard.Writes);
        Assert.Equal("no reply", vm.Status);
    }

    [Fact]
    public void Slider_changes_within_the_debounce_send_one_config_with_both()
    {
        _vm.Set("brightness", Json(3));
        Wait(100);
        _vm.Set("color", Json("#00FF00"));
        Wait(249);
        Assert.Empty(_keyboard.Writes);

        Wait(1);
        var write = Assert.Single(_keyboard.Writes);
        Assert.Equal(3, write[Brightness]);
        Assert.Equal((0, 0xFF, 0), (write[Red], write[Green], write[Blue]));
    }

    [Fact]
    public void A_debounced_write_sends_the_config_as_it_is_when_it_fires()
    {
        var winLock = _keyboard.Results.Hold();
        _vm.Set("winLock", Json(true));
        _vm.Set("brightness", Json(3));
        winLock.SetException(new TimeoutException("asleep"));
        Assert.False(_vm.WinLock);

        Wait(250);
        var write = _keyboard.Writes[^1];
        Assert.Equal(0, write[WinLock]);
        Assert.Equal(3, write[Brightness]);
    }

    [Fact]
    public void A_toggle_during_a_slider_drag_sends_both_in_one_write()
    {
        _vm.Set("brightness", Json(3));
        _vm.Set("wasdSwap", Json(true));
        Wait(1000);

        var write = Assert.Single(_keyboard.Writes);
        Assert.Equal(3, write[Brightness]);
        Assert.Equal(1, write[WasdSwap]);
    }

    [Fact]
    public void A_newer_config_write_covers_an_older_failure()
    {
        var winLock = _keyboard.Results.Hold();
        var wasd = _keyboard.Results.Hold();
        _vm.Set("winLock", Json(true));
        _vm.Set("wasdSwap", Json(true));
        winLock.SetException(new TimeoutException("asleep"));
        wasd.SetResult();

        Assert.True(_vm.WinLock);
        Assert.True(_vm.WasdSwap);
        Assert.Null(_vm.Status);
    }

    [Fact]
    public void A_failed_config_write_undoes_only_its_own_setting()
    {
        var winLock = _keyboard.Results.Hold();
        var wasd = _keyboard.Results.Hold();
        _vm.Set("winLock", Json(true));
        _vm.Set("wasdSwap", Json(true));
        winLock.SetResult();
        wasd.SetException(new TimeoutException("asleep"));

        Assert.True(_vm.WinLock);
        Assert.False(_vm.WasdSwap);
        Assert.StartsWith("Couldn't apply WASD/arrow swap", _vm.Status);
    }

    [Fact]
    public void Picking_a_colour_turns_rainbow_off()
    {
        _vm.Set("rainbow", Json(true));
        _vm.Set("color", Json("#FF0000"));
        Wait(250);

        var write = _keyboard.Writes[^1];
        Assert.Equal(0, write[Colorful]);
        Assert.Equal((0xFF, 0, 0), (write[Red], write[Green], write[Blue]));
    }

    [Fact]
    public void A_picked_colour_is_written_and_shown_as_red_green_blue()
    {
        _vm.Set("color", Json("#123456"));
        Wait(250);

        var write = _keyboard.Writes[^1];
        Assert.Equal((0x12, 0x34, 0x56), (write[Red], write[Green], write[Blue]));
        Assert.Equal("#123456", _vm.ColorHex);
    }

    [Fact]
    public void A_colour_that_is_not_hex_is_rejected()
    {
        Assert.Throws<FormatException>(() => _vm.Set("color", Json("zz")));
        Wait(250);

        Assert.Empty(_keyboard.Writes);
    }
}
