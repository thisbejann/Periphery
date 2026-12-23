using System.Text.RegularExpressions;
using Deque.AxeCore.Playwright;
using Deque.AxeCore.Commons;
using Microsoft.Playwright;

namespace Periphery.Flyout.Tests;

[Collection(nameof(Browser))]
public sealed partial class FlyoutPageTests(Browser browser)
{
    // A control Playwright can't act on fails in seconds rather than the default 30.
    const float ActionTimeoutMs = 5000;

    public static TheoryData<string> Views => ["home", "mouse", "keyboard", "headset", "mouse/all", "keyboard/all", "headset/all", "prefs"];

    static readonly Dictionary<string, string[]> KeysSent = new()
    {
        ["mouse"] = ["activeStage", "angleSnapping", "debounceMs", "liftOff", "longDistance", "motionSync", "pollingHz", "rippleControl", "sleep", "stageCount", "stages"],
        ["keyboard"] = ["brightness", "color", "effect", "polling", "rainbow", "reverse", "speed", "wasdSwap", "winLock"],
        // Speed is missing: the effects this walk lands on (Always on, Off) have none.
        ["akko"] = ["brightness", "color", "effect", "polling", "rainbow", "sleep"],
        ["headset"] = ["band", "effect", "eqEnabled", "eqPreset", "micEffect", "micMuted", "micVolume", "muted", "volume"],
    };

    // The WCAG A and AA rules, without axe's best practices: the page is a flyout, not a document with landmarks.
    // label-content-name-mismatch is off because a toggle card shows its state ("Motion sync Off") and carries
    // it in aria-pressed, so its name is the setting alone.
    static readonly AxeRunOptions Wcag = new()
    {
        RunOnly = new() { Type = "tag", Values = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"] },
        Rules = new() { ["label-content-name-mismatch"] = new() { Enabled = false } },
    };

    async Task<Flyout> OpenAsync(Devices devices)
    {
        var flyout = await Flyout.OpenAsync(browser.Chromium);
        flyout.Page.SetDefaultTimeout(ActionTimeoutMs);
        await flyout.PushAsync(devices.All);
        return flyout;
    }

    // Controls a screen reader (and Windows UI Automation, through WebView2) would announce without a name.
    [GeneratedRegex(@"^\s*- (button|checkbox|combobox|img|link|radio|slider|spinbutton|switch|textbox)\b(?! "")", RegexOptions.Multiline)]
    private static partial Regex Unnamed();

    [Theory]
    [MemberData(nameof(Views))]
    public async Task Every_control_and_image_has_an_accessible_name(string view)
    {
        using var devices = await Devices.LoadAsync();
        await using var flyout = await OpenAsync(devices);
        await flyout.ShowAsync(view);

        var tree = await flyout.Page.Locator("body").AriaSnapshotAsync();
        Assert.False(Unnamed().IsMatch(tree), $"An unnamed control or image in {view}:\n{tree}");

        // The aria snapshot leaves out a canvas, which WebView2 still reports to UI Automation as an unnamed image.
        var graphics = await flyout.Page.EvaluateAsync<string[]>("""
            () => [...document.querySelectorAll('svg, canvas, img')]
              .filter(e => !e.closest('[aria-hidden="true"], [inert]') && !e.getAttribute('aria-label') && !e.getAttribute('alt'))
              .map(e => e.outerHTML.slice(0, 80))
            """);
        Assert.True(graphics.Length == 0, $"Unnamed graphics in {view}:\n{string.Join('\n', graphics)}");
    }

    [Theory]
    [MemberData(nameof(Views))]
    public async Task Axe_finds_no_violations(string view)
    {
        using var devices = await Devices.LoadAsync();
        await using var flyout = await OpenAsync(devices);
        await flyout.ShowAsync(view);

        var result = await flyout.Page.RunAxe(Wcag);
        var violations = result.Violations.Select(v => $"{v.Id}: {v.Help}\n  " + string.Join("\n  ", v.Nodes.Select(n => n.Html)));
        Assert.True(result.Violations.Length == 0, string.Join('\n', violations));
    }

    /// <summary>
    /// Works every control in the device's cards and in its "All settings" panel the way a user would, hands
    /// each change the page sends to the view model the way FlyoutBridge does, and sends the new snapshot back.
    /// A key or value shape the view model doesn't accept fails here instead of in the app's log.
    /// </summary>
    [Theory]
    [InlineData("mouse")]
    [InlineData("keyboard")]
    [InlineData("akko")]
    [InlineData("headset")]
    public async Task Every_control_sends_a_change_the_view_model_accepts(string which)
    {
        bool akko = which == "akko";
        string kind = akko ? "keyboard" : which;
        using var devices = await Devices.LoadAsync(useAkko: akko);
        await using var flyout = await OpenAsync(devices);
        var device = devices[kind];
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        var rejected = new List<string>();

        async Task Act(Func<Task> action)
        {
            await action();
            foreach (var message in await flyout.TakeSentAsync())
            {
                if (message.GetProperty("type").GetString() != "set") continue;
                Assert.Equal(device.Id, message.GetProperty("device").GetString());
                var key = message.GetProperty("key").GetString()!;
                var value = message.GetProperty("value");
                keys.Add(key.Split('.')[0]);
                try
                {
                    device.Set(key, value);
                }
                catch (Exception ex)
                {
                    rejected.Add($"{key} = {value.GetRawText()}: {ex.GetType().Name}: {ex.Message}");
                }
            }
            await flyout.PushAsync(devices.All);
        }

        await flyout.ShowAsync(kind);
        await WorkControls(flyout.Page.Locator(".cos"), Act);
        await flyout.Page.ClickAsync("[data-all]");
        await WorkControls(flyout.Page.Locator(".vbx-pop"), Act);

        Assert.True(rejected.Count == 0, string.Join('\n', rejected));
        Assert.Equal(KeysSent[which], keys);
    }

    static async Task WorkControls(ILocator scope, Func<Func<Task>, Task> act)
    {
        // Counted again after each change: the snapshot that follows can add or remove controls (DPI stages).
        async Task Each(string selector, Func<ILocator, Task> use)
        {
            var controls = scope.Locator(selector);
            for (int i = 0; i < await controls.CountAsync(); i++) await act(() => use(controls.Nth(i)));
        }

        await Each("button[data-set]:enabled", b => b.ClickAsync());
        await Each("select[data-set]:enabled", async select =>
        {
            var other = await select.EvaluateAsync<string?>("s => [...s.options].find(o => !o.selected && !o.disabled)?.value ?? null");
            if (other is not null) await select.SelectOptionAsync(other);
        });
        await Each("input[type=range]:enabled", async range => await range.FillAsync(await range.GetAttributeAsync("max") ?? "0"));
        await Each("input[type=radio][data-set]:enabled:not(:checked)", radio => radio.CheckAsync());
        // Typed values are sent when the box is committed with Enter, which blurs it.
        await Each("input.num:enabled", async box => { await box.FillAsync("1200"); await box.PressAsync("Enter"); });
        await Each("input.hex:enabled", async box => { await box.FillAsync("#FF0000"); await box.PressAsync("Enter"); });
    }

    [Theory]
    [InlineData("zzz")]
    [InlineData("#12")]
    [InlineData("#GGGGGG")]
    [InlineData("")]
    public async Task A_bad_hex_colour_is_marked_invalid_and_not_sent(string typed)
    {
        using var devices = await Devices.LoadAsync();
        await using var flyout = await OpenAsync(devices);
        await flyout.ShowAsync("keyboard/all");
        await flyout.TakeSentAsync();
        var box = flyout.Page.Locator("input.hex");
        var hint = flyout.Page.Locator(".hexhint");
        Assert.False(await hint.IsVisibleAsync());

        await box.FillAsync(typed);
        await box.PressAsync("Enter");

        Assert.Equal("true", await box.GetAttributeAsync("aria-invalid"));
        Assert.Equal("color-hint", await box.GetAttributeAsync("aria-describedby"));
        Assert.True(await hint.IsVisibleAsync());
        Assert.DoesNotContain(await flyout.TakeSentAsync(), m => m.GetProperty("type").GetString() == "set");

        await box.FillAsync("#ff8800");
        await box.PressAsync("Enter");

        Assert.Equal("false", await box.GetAttributeAsync("aria-invalid"));
        Assert.Null(await box.GetAttributeAsync("aria-describedby"));
        Assert.False(await hint.IsVisibleAsync());
        var sent = Assert.Single(await flyout.TakeSentAsync(), m => m.GetProperty("type").GetString() == "set");
        Assert.Equal("color", sent.GetProperty("key").GetString());
        Assert.Equal("#ff8800", sent.GetProperty("value").GetString());
    }

    [Fact]
    public async Task Picking_a_swatch_replaces_a_bad_hex_colour_even_if_no_state_changed()
    {
        using var devices = await Devices.LoadAsync();
        await using var flyout = await OpenAsync(devices);
        await flyout.ShowAsync("keyboard/all");
        var box = flyout.Page.Locator("input.hex");
        await box.FillAsync("zzz");
        await box.PressAsync("Enter");

        await flyout.Page.ClickAsync(".vbx-pop .swatch");
        await flyout.PushAsync(devices.All);

        Assert.Equal(devices.Keyboard.ColorHex, await box.InputValueAsync());
        Assert.Null(await box.GetAttributeAsync("aria-invalid"));
        Assert.False(await flyout.Page.Locator(".hexhint").IsVisibleAsync());
    }

    [Theory]
    [InlineData("headset")]
    [InlineData("headset/all")]
    public async Task Gains_that_match_no_preset_show_no_preset_selected(string view)
    {
        using var devices = await Devices.LoadAsync(eqGains: [3, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        Assert.Null(devices.Headset.EqPreset);
        await using var flyout = await OpenAsync(devices);
        await flyout.ShowAsync(view);

        var scope = view.EndsWith("/all", StringComparison.Ordinal) ? ".vbx-pop" : ".cos";
        var shown = await flyout.Page.Locator($"{scope} select[data-set=eqPreset]").EvaluateAsync<string>("s => s.selectedOptions[0]?.textContent ?? ''");
        Assert.NotEqual("Flat", shown);
    }
}
