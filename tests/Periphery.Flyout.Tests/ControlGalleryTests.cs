using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Time.Testing;
using Periphery.Core.Devices;
using Periphery.Core.Tests.ViewModels;
using Periphery.ViewModels;

namespace Periphery.Flyout.Tests;

/// <summary>A device showing one of every control the schema has, so a new control type can't skip these checks.</summary>
sealed class GalleryViewModel(Peripheral device, TimeProvider time) : DeviceViewModel(device, time)
{
    public static readonly ChoiceOption[] Options = [new(1, "One"), new(2, "Two")];

    public IReadOnlyList<Control> CardControls { get; } =
    [
        new ToggleControl("toggle", "A toggle", false) { Anchor = "hs.led" },
        new ChoiceControl("choice", "A choice", 1, Options) { Anchor = "hs.led" },
        new RangeControl("range", "A range", 5, 0, 10) { Anchor = "hs.led", Lead = new ToggleControl("lead", "A lead", false) { Icons = ["a", "b"] } },
        new BatteryControl("battery", "A battery", 50, null) { Anchor = "hs.led" },
        new AwayControl("away", "An away card", "Off", "Wake it") { Anchor = "hs.led" },
        new RangeControl("stepper", "A stepper", 2, 0, 4) { Anchor = "hs.led", Stepper = true },
        new ColourControl("colour", "A colour", "#FF0000", ["#FF0000"], true) { Anchor = "hs.led" },
        new InfoControl("info", "A fact", "Orange") { Anchor = "hs.led", Swatch = "#F68641", Source = "Somewhere" },
    ];

    public IReadOnlyList<Control> PanelControls { get; } =
    [
        new ToggleControl("toggle", "A toggle", false),
        new ChoiceControl("choice", "A choice", 1, Options),
        new RangeControl("range", "A range", 5, 0, 10),
        new BandsControl("bands", "Bands", [new("Low", 0), new("High", 0)], -6, 6, true),
        new ColourControl("colour", "A colour", "#FF0000", ["#FF0000"], true),
        new StagesControl("stages", "Stages", 0, [400, 800], true),
    ];

    protected override string LoadedSummary => "Gallery";
    protected override IReadOnlyList<Control> Cards() => CardControls;
    protected override bool HasPanel => true;
    protected override IReadOnlyList<ControlSection> Sections() => [new("Everything", PanelControls)];
    protected override Task LoadCoreAsync() => Task.CompletedTask;
}

[Collection(nameof(Browser))]
public sealed class ControlGalleryTests(Browser browser)
{
    [Fact]
    public void The_gallery_has_every_control_type()
    {
        using var headset = new FakeHeadset();
        var gallery = new GalleryViewModel(headset, new FakeTimeProvider());
        var types = typeof(Control).GetCustomAttributes<JsonDerivedTypeAttribute>().Select(a => a.DerivedType);
        Assert.Empty(types.Except(gallery.CardControls.Concat(gallery.PanelControls).Select(c => c.GetType())));
    }

    [Theory]
    [InlineData("headset")]
    [InlineData("headset/all")]
    public async Task Every_control_type_renders_with_an_accessible_name(string view)
    {
        SynchronizationContext.SetSynchronizationContext(null);
        using var headset = new FakeHeadset();
        var gallery = new GalleryViewModel(headset, new FakeTimeProvider());
        await gallery.LoadAsync();
        await using var flyout = await Flyout.OpenAsync(browser.Chromium);
        await flyout.PushAsync(gallery);
        await flyout.ShowAsync(view);

        var scope = view.EndsWith("/all", StringComparison.Ordinal) ? ".vbx-pop" : ".cos";
        var unnamed = await flyout.Page.EvaluateAsync<string[]>("""
            scope => [...document.querySelector(scope).querySelectorAll('button, input, select')]
              .filter(e => !(e.getAttribute('aria-label') || '').trim() && !(e.textContent || '').trim())
              .map(e => e.outerHTML.slice(0, 120))
            """, scope);
        Assert.True(unnamed.Length == 0, string.Join('\n', unnamed));
        Assert.True(await flyout.Page.Locator($"{scope} button, {scope} input, {scope} select").CountAsync() > 0);
    }
}
