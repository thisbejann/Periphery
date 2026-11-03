using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Periphery.Core;
using Periphery.Core.Devices;
using Periphery.Core.Hid;

namespace Periphery.ViewModels;

/// <summary>Base for a device panel: load/apply plumbing, status line, and change suppression while loading.</summary>
public abstract partial class DeviceViewModel : ObservableObject
{
    readonly Dictionary<string, ITimer> _debouncers = [];
    readonly Dictionary<string, PendingWrite> _pending = [];
    readonly TimeProvider _time;
    readonly WriteRollback _rollback;
    int _writesInFlight;
    bool _reloadWhenWritesSettle;
    bool _statusFromLoad;
    readonly List<(string Key, JsonElement Value)> _setsDuringLoad = [];

    protected DeviceViewModel(Peripheral device, TimeProvider time)
    {
        Device = device;
        _time = time;
        _rollback = new(OnWriteFailed, () => Status = null);
    }

    void OnWriteFailed(string what, Exception ex)
    {
        Status = $"Couldn't apply {what}: {Describe(ex)}";
        _statusFromLoad = false;
        Log.Warn($"Apply {what} on {Name}: {ex}");
    }

    public Peripheral Device { get; }
    public string Id => Device.Id;
    public string Name => Device.Name;
    public string Detail => Device.Detail;
    public PeripheralKind Kind => Device.Kind;

    /// <summary>Short status for the home view and the tray tooltip, e.g. battery level.</summary>
    [ObservableProperty] public partial string? Badge { get; set; }
    [ObservableProperty] public partial string? Status { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial bool IsLoaded { get; set; }

    /// <summary>The colourway's name, e.g. "Phantom Orange".</summary>
    [ObservableProperty] public partial string? Finish { get; set; }
    /// <summary>The colourway's swatch as #RRGGBB; the 3D model takes this colour.</summary>
    [ObservableProperty] public partial string? Swatch { get; set; }

    /// <summary>Shows the colourway the vendor app reports, or none.</summary>
    protected void ShowSkin(string? name, string? swatch)
    {
        Finish = name;
        Swatch = swatch;
    }

    /// <summary>What the flyout page shows for this device; <c>settings</c> is null for devices without them.</summary>
    public object Snapshot() => new
    {
        id = Id,
        kind = Kind.ToString().ToLowerInvariant(),
        name = Name,
        detail = Detail,
        badge = Badge,
        status = Status,
        busy = IsBusy,
        loaded = IsLoaded,
        finish = Finish is null ? null : new { name = Finish, hex = Swatch },
        summary = Summary,
        rank = Rank,
        look = Look,
        cards = Cards(),
        more = HasPanel,
        sections = Sections(),
        footer = Footer,
        settings = SettingsSnapshot(),
    };

    /// <summary>The device's line on the home view.</summary>
    public string Summary => Rank == 0 ? "Detected"
        : !IsLoaded ? IsBusy ? "Reading…" : Status is null ? "…" : "Unavailable"
        : LoadedSummary;

    protected abstract string LoadedSummary { get; }

    /// <summary>Which device of a kind takes its place on the desk: the highest. 0 means it has no settings at all.</summary>
    protected virtual int Rank => 1;

    /// <summary>What the device's 3D model shows.</summary>
    protected virtual object Look => Kind switch
    {
        PeripheralKind.Keyboard => new KeyboardLook("static", 0.5, 0.5, false, false, "#3B82F6"),
        PeripheralKind.Headset => new HeadsetLook(Swatch, false, 60),
        _ => new MouseLook(Swatch),
    };

    /// <summary>The cards on the desk, in order; null until this device has moved to controls.</summary>
    protected virtual IReadOnlyList<Control>? Cards() => null;

    /// <summary>Whether the cards end in a way into the "All settings" panel.</summary>
    protected virtual bool HasPanel => false;

    /// <summary>The "All settings" panel.</summary>
    protected virtual IReadOnlyList<ControlSection> Sections() => [];

    /// <summary>The small print at the bottom of the panel.</summary>
    protected virtual string? Footer => null;

    protected virtual object? SettingsSnapshot() => null;

    /// <summary>
    /// Applies a change from the page. <paramref name="key"/> names a field of <see cref="SettingsSnapshot"/>.
    /// A change that arrives while values are being loaded is applied once the load succeeds, so the load
    /// can't overwrite it and it still gets written.
    /// </summary>
    public void Set(string key, JsonElement value)
    {
        if (Loading) _setsDuringLoad.Add((key, value.Clone()));
        else SetCore(key, value);
    }

    protected virtual void SetCore(string key, JsonElement value) => throw new InvalidOperationException($"{Name} has no settings");

    /// <summary>
    /// After a failed load the device's values are unknown and a set may have nothing to write, so the queued
    /// changes are dropped; they never changed the UI, which keeps showing what was last loaded.
    /// </summary>
    void ApplySetsFromLoad(bool loaded)
    {
        var sets = _setsDuringLoad.ToArray();
        _setsDuringLoad.Clear();
        if (!loaded)
        {
            if (sets.Length > 0) Log.Warn($"Dropped {sets.Length} change(s) to {Name} made while a failed load ran");
            return;
        }
        foreach (var (key, value) in sets)
        {
            try
            {
                SetCore(key, value);
            }
            catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or FormatException or ArgumentException)
            {
                Log.Warn($"Ignored {key} change on {Name}: {ex.Message}");
            }
        }
    }

    /// <summary>Guards a value from the page against the options this device offers.</summary>
    protected static T OneOf<T>(IEnumerable<T> options, T value) =>
        options.Contains(value) ? value : throw new InvalidOperationException($"{value} isn't one of the options");

    /// <summary>True while values are being populated from the device; setters must not write back.</summary>
    protected bool Loading { get; private set; }

    bool WritesSettled => _writesInFlight == 0 && _pending.Count == 0;

    /// <summary>
    /// Reads every value from the device. While writes are pending or in flight the read would return the old
    /// values, so the load waits until they settle. A "Couldn't apply" line stays; only a load error is cleared.
    /// </summary>
    public async Task LoadAsync()
    {
        if (IsBusy) return;
        if (!WritesSettled)
        {
            _reloadWhenWritesSettle = true;
            return;
        }
        IsBusy = true;
        Loading = true;
        bool loaded = false;
        try
        {
            if (_statusFromLoad) Status = null;
            _statusFromLoad = false;
            await LoadCoreAsync();
            IsLoaded = loaded = true;
        }
        catch (Exception ex)
        {
            Status = Describe(ex);
            _statusFromLoad = true;
            Log.Warn($"Load {Name}: {ex.Message}");
        }
        finally
        {
            Loading = false;
            IsBusy = false;
        }
        ApplySetsFromLoad(loaded);
    }

    protected abstract Task LoadCoreAsync();

    /// <summary>
    /// Runs a device write unless values are being loaded; reports failures in <see cref="Status"/>.
    /// <paramref name="target"/> names the state the write sends in full, so a newer success of it covers this write.
    /// </summary>
    protected async void Apply(string target, Func<Task> write, string what, Action undo)
    {
        if (Loading) return;
        if (_pending.Remove(target, out var pending))
        {
            _debouncers[target].Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            undo += pending.Undo;
        }
        _writesInFlight++;
        try
        {
            await _rollback.RunAsync(target, what, write, () => UndoWithoutWriting(undo));
        }
        finally
        {
            _writesInFlight--;
            if (_reloadWhenWritesSettle && WritesSettled)
            {
                _reloadWhenWritesSettle = false;
                _ = LoadAsync();
            }
        }
    }

    void UndoWithoutWriting(Action undo)
    {
        bool loading = Loading;
        Loading = true;
        try
        {
            undo();
        }
        finally
        {
            Loading = loading;
        }
    }

    /// <summary>Like <see cref="Apply"/> but coalesces rapid changes (slider drags) per target.</summary>
    protected void ApplyDebounced(string target, Func<Task> write, string what, Action undo, int delayMs = 250)
    {
        if (Loading) return;
        if (_pending.Remove(target, out var pending)) undo += pending.Undo;
        _pending[target] = new PendingWrite(write, what, undo);
        if (!_debouncers.TryGetValue(target, out var timer))
            _debouncers[target] = timer = _time.CreateTimer(_ => OnDebounceElapsed(target), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        timer.Change(TimeSpan.FromMilliseconds(delayMs), Timeout.InfiniteTimeSpan);
    }

    void OnDebounceElapsed(string target)
    {
        if (_pending.Remove(target, out var pending)) Apply(target, pending.Write, pending.What, pending.Undo);
    }

    sealed record PendingWrite(Func<Task> Write, string What, Action Undo);

    protected static string Describe(Exception ex) => ex switch
    {
        DeviceGoneException => "device disconnected",
        TimeoutException t => t.Message,
        _ => ex.Message,
    };
}

public sealed class UnsupportedViewModel(Peripheral device, TimeProvider time) : DeviceViewModel(device, time)
{
    protected override string LoadedSummary => "Detected";
    protected override int Rank => 0;
    protected override Task LoadCoreAsync() => Task.CompletedTask;
}
