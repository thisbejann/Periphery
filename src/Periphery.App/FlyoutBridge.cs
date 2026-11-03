using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.Json;
using System.Windows.Threading;
using Periphery.ViewModels;
using Periphery.Core;

namespace Periphery.App;

/// <summary>
/// The flyout page's link to the view models. Posts the whole app state as one JSON snapshot whenever
/// anything changes (coalesced to one post per dispatcher pass) and applies the page's commands:
/// <code>
/// page → app  { type: "ready" | "refresh" | "close" }
///             { type: "select" | "retry", device: id }
///             { type: "set", device: id, key: "brightness", value: 3 }
///             { type: "pref", key: "viewMode", value: "iso" }
/// app → page  { type: "state", prefs: {…}, devices: [{ id, kind, name, …, summary, look, cards: [control], sections: [{ title, controls: [control] }] }], … }
/// </code>
/// The view models stay the source of truth; their setters do the device writes as before.
/// </summary>
sealed class FlyoutBridge
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    readonly MainViewModel _main;
    readonly Action<string> _post;
    readonly Action _close;
    readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    readonly string _version = typeof(FlyoutBridge).Assembly.GetName().Version?.ToString(3) ?? "";
    AppSettings _settings = AppSettings.Load();
    bool _pending;

    public FlyoutBridge(MainViewModel main, Action<string> post, Action close)
    {
        _main = main;
        _post = post;
        _close = close;
        main.PropertyChanged += OnChanged;
        main.Devices.CollectionChanged += OnDevicesChanged;
        foreach (var device in main.Devices) device.PropertyChanged += OnChanged;
    }

    /// <summary>Handles one message from the page. Anything malformed is logged and dropped.</summary>
    public void Receive(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var message = doc.RootElement;
            switch (message.GetProperty("type").GetString())
            {
                case "ready":
                    break;
                case "close":
                    _close();
                    return;
                case "refresh":
                    _ = _main.RefreshCommand.ExecuteAsync(null);
                    break;
                case "select":
                    if (Find(message) is { } selected) _main.Selected = selected;
                    break;
                case "retry":
                    if (Find(message) is { IsBusy: false } retry) _ = retry.LoadAsync();
                    break;
                case "set":
                    Find(message)?.Set(message.GetProperty("key").GetString()!, message.GetProperty("value"));
                    break;
                case "pref":
                    SetPref(message.GetProperty("key").GetString()!, message.GetProperty("value"));
                    break;
                default:
                    throw new InvalidOperationException("unknown message type");
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException)
        {
            Log.Warn($"Ignored flyout message {json}: {ex.Message}");
        }
        // Echo the result even when nothing changed, so a control the page moved snaps back.
        Schedule();
    }

    DeviceViewModel? Find(JsonElement message)
    {
        var id = message.GetProperty("device").GetString();
        return _main.Devices.FirstOrDefault(d => d.Id == id);
    }

    void SetPref(string key, JsonElement value)
    {
        if (key == "startWithWindows")
        {
            StartupRegistration.SetEnabled(value.GetBoolean());
            return;
        }
        var updated = key switch
        {
            "viewMode" when AppSettings.ViewModes.Contains(value.GetString()) => _settings with { ViewMode = value.GetString()! },
            "fps" when AppSettings.FpsCaps.Contains(value.GetString()) => _settings with { Fps = value.GetString()! },
            "labels" => _settings with { Labels = value.GetBoolean() },
            "reduceMotion" => _settings with { ReduceMotion = value.GetBoolean() },
            _ => throw new InvalidOperationException($"bad preference {key}"),
        };
        if (updated == _settings) return;
        _settings = updated;
        _settings.Save();
    }

    void OnDevicesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (DeviceViewModel gone in e.OldItems ?? Array.Empty<DeviceViewModel>()) gone.PropertyChanged -= OnChanged;
        foreach (DeviceViewModel added in e.NewItems ?? Array.Empty<DeviceViewModel>()) added.PropertyChanged += OnChanged;
        Schedule();
    }

    void OnChanged(object? sender, PropertyChangedEventArgs e) => Schedule();

    /// <summary>Posts once after the current burst of changes; a device load touches dozens of properties.</summary>
    public void Schedule()
    {
        if (_pending) return;
        _pending = true;
        _dispatcher.BeginInvoke(() =>
        {
            _pending = false;
            _post(JsonSerializer.Serialize(Snapshot(), Json));
        }, DispatcherPriority.Background);
    }

    object Snapshot() => new
    {
        type = "state",
        version = _version,
        scanning = _main.IsScanning,
        summary = _main.Summary,
        selected = _main.Selected?.Id,
        prefs = new
        {
            _settings.ViewMode,
            _settings.Fps,
            _settings.Labels,
            _settings.ReduceMotion,
            startWithWindows = StartupRegistration.IsEnabled,
        },
        devices = _main.Devices.Select(d => d.Snapshot()),
    };
}
