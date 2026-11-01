using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Periphery.ViewModels;

namespace Periphery.Flyout.Tests;

/// <summary>One headless Chromium for the whole run; it's installed on first use, like the app installs WebView2.</summary>
public sealed class Browser : IAsyncLifetime
{
    IPlaywright? _playwright;

    public IBrowser Chromium { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var exit = Microsoft.Playwright.Program.Main(["install", "--only-shell", "chromium"]);
        if (exit != 0) throw new InvalidOperationException($"Installing Chromium for Playwright failed with exit code {exit}");
        _playwright = await Playwright.CreateAsync();
        Chromium = await _playwright.Chromium.LaunchAsync();
    }

    public async Task DisposeAsync()
    {
        await Chromium.DisposeAsync();
        _playwright?.Dispose();
    }
}

[CollectionDefinition(nameof(Browser))]
public sealed class BrowserCollection : ICollectionFixture<Browser>;

/// <summary>
/// The flyout page (src/Periphery.App/Web) in a headless browser, with a fake <c>chrome.webview</c> in place of
/// FlyoutBridge: <see cref="PushAsync"/> sends a state snapshot the way the bridge does, <see cref="TakeSentAsync"/>
/// returns what the page posted back. The 3D desk is replaced by a stub engine, so nothing needs WebGL.
/// </summary>
sealed class Flyout(IPage page) : IAsyncDisposable
{
    // The origin FlyoutWindow maps the Web folder to.
    const string Origin = "https://periphery.example/";
    static readonly string WebDir = Path.Combine(AppContext.BaseDirectory, "Web");
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    const string FakeBridge = """
        window.__sent = [];
        const listeners = [];
        window.chrome = { webview: {
          postMessage: m => window.__sent.push(m),
          addEventListener: (type, f) => { if (type === 'message') listeners.push(f); },
        } };
        window.__push = json => { const data = JSON.parse(json); listeners.forEach(f => f({ data })); };
        """;

    // DEVICES comes from the real desk.js, so the stub can't drift from the list the page lays out. Like the
    // real engine, attach puts a canvas in the stage, so the accessibility checks see it.
    static readonly string StubDesk = Regex.Match(File.ReadAllText(Path.Combine(WebDir, "desk.js")), @"export const DEVICES = .*;").Value + """

        export function createEngine() {
          const noop = () => {};
          return { attach: el => el.appendChild(document.createElement('canvas')), invalidate: noop, project: () => null,
            setFocus: noop, setInsets: noop, setMode: noop, setScene: noop };
        }
        """;

    public IPage Page { get; } = page;

    public static async Task<Flyout> OpenAsync(IBrowser browser)
    {
        // The flyout window's size.
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 420, Height = 700 } });
        await page.AddInitScriptAsync(FakeBridge);
        await page.RouteAsync(Origin + "**", route =>
        {
            var file = new Uri(route.Request.Url).AbsolutePath.TrimStart('/');
            var path = Path.Combine(WebDir, file);
            return file == "desk.js" ? route.FulfillAsync(new() { Body = StubDesk, ContentType = "text/javascript" })
                : File.Exists(path) ? route.FulfillAsync(new() { Path = path, ContentType = ContentType(file) })
                : route.FulfillAsync(new() { Status = 404 });
        });
        await page.GotoAsync(Origin + "index.html");
        await page.WaitForFunctionAsync("() => __sent.some(m => m.type === 'ready')");
        var flyout = new Flyout(page);
        await flyout.TakeSentAsync();
        return flyout;
    }

    static string ContentType(string file) => Path.GetExtension(file) switch
    {
        ".html" => "text/html",
        ".js" => "text/javascript",
        ".css" => "text/css",
        _ => "application/octet-stream",
    };

    /// <summary>Sends the state message FlyoutBridge.Snapshot builds for these devices, with default preferences.</summary>
    public Task PushAsync(params DeviceViewModel[] devices) => Page.EvaluateAsync("json => __push(json)", JsonSerializer.Serialize(new
    {
        type = "state",
        version = "1.0.0",
        scanning = false,
        summary = $"{devices.Length} devices",
        selected = (string?)null,
        // Reduced motion: the page skips its entrance animation.
        prefs = new { viewMode = "3d", fps = "60", labels = true, reduceMotion = true, startWithWindows = false },
        devices = devices.Select(d => d.Snapshot()),
    }, Json));

    /// <summary>The messages the page has posted since the last call.</summary>
    public async Task<JsonElement[]> TakeSentAsync()
    {
        var json = await Page.EvaluateAsync<string>("() => JSON.stringify(__sent.splice(0))");
        return [.. JsonDocument.Parse(json).RootElement.EnumerateArray().Select(m => m.Clone())];
    }

    /// <summary>
    /// Goes to a view: "home", a device kind for its cards, "kind/all" for every setting of that device, or
    /// "prefs" for the gear popover.
    /// </summary>
    public async Task ShowAsync(string view)
    {
        if (view == "home") return;
        if (view == "prefs")
        {
            await Page.ClickAsync("#gear");
            return;
        }
        var parts = view.Split('/');
        await Page.ClickAsync($"[data-open={parts[0]}]");
        if (parts is [_, "all"]) await Page.ClickAsync("[data-all]");
    }

    public ValueTask DisposeAsync() => new(Page.CloseAsync());
}
