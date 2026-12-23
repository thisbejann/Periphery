using Microsoft.Extensions.Time.Testing;
using Periphery.Core.Keyboard;
using Periphery.ViewModels;

namespace Periphery.Core.Tests.ViewModels;

public sealed class AkkoKeyboardViewModelTests : IDisposable
{
    static readonly RongyuanStatus Asleep = new(false, 0, Ry5088Paired.Keyboard, null);

    readonly FakeAkkoKeyboard _keyboard = new();
    readonly AkkoKeyboardViewModel _vm;

    public AkkoKeyboardViewModelTests()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        _vm = new(_keyboard, _keyboard, new FakeTimeProvider());
    }

    public void Dispose() => _keyboard.Dispose();

    [Fact]
    public async Task The_badge_and_summary_show_the_battery()
    {
        await _vm.LoadAsync();

        Assert.Equal("71%", _vm.Badge);
        Assert.Equal("71%", _vm.Summary);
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
