using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Periphery.Core.Headset;
using Periphery.Core.Mouse;
using Periphery.ViewModels;

namespace Periphery.Core.Tests.ViewModels;

/// <summary>
/// Pins what each device tells the flyout to draw, against the JSON in Descriptors/. A change to any control shows
/// up as a diff of those files in review. After a deliberate change, run with UPDATE_DESCRIPTORS=1 and read the diff.
/// </summary>
public sealed class DescriptorTests
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    readonly FakeTimeProvider _time = new();

    public DescriptorTests() => SynchronizationContext.SetSynchronizationContext(null);

    static void AssertPinned(string name, DeviceViewModel device, [CallerFilePath] string here = "")
    {
        var path = Path.Combine(Path.GetDirectoryName(here)!, "Descriptors", name + ".json");
        var actual = JsonSerializer.Serialize(device.Snapshot(), Json).ReplaceLineEndings("\n") + "\n";
        if (Environment.GetEnvironmentVariable("UPDATE_DESCRIPTORS") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, actual);
        }
        Assert.Equal(File.ReadAllText(path).ReplaceLineEndings("\n"), actual);
    }

    static EndpointInfo Speaker => new("{test-speaker}", "Speakers (Test headset)", false);
    static EndpointInfo Mic => new("{test-mic}", "Microphone (Test headset)", true);

    async Task<HeadsetViewModel> Headset(AudioHeadset headset)
    {
        var vm = new HeadsetViewModel(headset, _time);
        await vm.LoadAsync();
        await vm.RefreshBatteryAsync();
        return vm;
    }

    [Fact]
    public async Task Headset_with_a_dongle_and_dsp()
    {
        using var headset = new FakeHeadset(Speaker, Mic) { Battery = new(HeadsetPower.OnBattery, 72) };
        AssertPinned("headset-dsp", await Headset(headset));
    }

    [Fact]
    public async Task Headset_charging()
    {
        using var headset = new FakeHeadset(Speaker, Mic) { Battery = new(HeadsetPower.Charging, 41) };
        AssertPinned("headset-charging", await Headset(headset));
    }

    [Fact]
    public async Task Headset_turned_off()
    {
        using var headset = new FakeHeadset(Speaker, Mic) { Battery = HeadsetBattery.Off };
        AssertPinned("headset-off", await Headset(headset));
    }

    [Fact]
    public async Task Plain_headset_has_no_way_into_its_panel()
    {
        using var headset = new AudioHeadset("Plain headset", Speaker, Mic, "");
        AssertPinned("headset-plain", await Headset(headset));
    }

    [Fact]
    public async Task Headset_without_a_mic()
    {
        using var headset = new AudioHeadset("Speaker only", Speaker, null, "");
        AssertPinned("headset-no-mic", await Headset(headset));
    }

    async Task<MouseViewModel> Mouse(FakeMouse mouse)
    {
        var vm = new MouseViewModel(mouse, mouse, _time);
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task Mouse_awake_with_battery_and_colourway()
    {
        using var mouse = new FakeMouse(FakeMouse.TestSettings()) { Battery = new MouseBattery(75, false) };
        var vm = await Mouse(mouse);
        vm.Finish = "Phantom Orange";
        vm.Swatch = "#F68641";
        AssertPinned("mouse-awake", vm);
    }

    [Fact]
    public async Task Mouse_charging_without_a_colourway()
    {
        using var mouse = new FakeMouse(FakeMouse.TestSettings()) { Battery = new MouseBattery(41, true) };
        AssertPinned("mouse-charging", await Mouse(mouse));
    }

    [Fact]
    public async Task Mouse_asleep_offers_only_a_retry()
    {
        using var mouse = new FakeMouse(FakeMouse.TestSettings()) { Online = false };
        AssertPinned("mouse-asleep", await Mouse(mouse));
    }

    [Fact]
    public async Task Mouse_with_an_unknown_sensor_cannot_edit_dpi()
    {
        using var mouse = new FakeMouse(FakeMouse.TestSettings()) { Sensor = MouseSensor.Unknown };
        AssertPinned("mouse-unknown-sensor", await Mouse(mouse));
    }

    [Fact]
    public void A_control_cannot_be_built_without_a_name()
    {
        Assert.Throws<ArgumentException>(() => new ToggleControl("key", " ", false));
        Assert.Throws<ArgumentException>(() => new ToggleControl("key", "Label", false) { Name = "" });
    }

    [Theory]
    [InlineData("effect.99999999999")]
    [InlineData("effect.x")]
    public async Task A_malformed_effect_key_is_rejected_like_any_unknown_key(string key)
    {
        using var headset = new FakeHeadset(Speaker, Mic);
        var vm = await Headset(headset);

        Assert.Throws<InvalidOperationException>(() => vm.Set(key, Fakes.Json(true)));
    }

    [Fact]
    public async Task An_effect_row_sends_a_key_the_view_model_accepts()
    {
        using var headset = new FakeHeadset(Speaker, Mic);
        var vm = await Headset(headset);

        vm.Set("micEffect.0", Fakes.Json(true));

        Assert.True(vm.MicEffects[0].IsOn);
        Assert.Single(headset.ToggleWrites);
    }
}
