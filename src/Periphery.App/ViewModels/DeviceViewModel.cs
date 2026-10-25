using System.Text.Json;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Periphery.Core;
using Periphery.Core.Devices;
using Periphery.Core.Hid;

namespace Periphery.App.ViewModels;

/// <summary>Base for a device panel: load/apply plumbing, status line, and change suppression while loading.</summary>
public abstract partial class DeviceViewModel : ObservableObject
{
    readonly Dictionary<string, DispatcherTimer> _debouncers = [];
    readonly WriteRollback _rollback;

    protected DeviceViewModel(Peripheral device)
    {
        Device = device;
        _rollback = new(OnWriteFailed, () => Status = null);
    }

    void OnWriteFailed(string what, Exception ex)
    {
        Status = $"Couldn't apply {what}: {Describe(ex)}";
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
        settings = SettingsSnapshot(),
    };

    protected virtual object? SettingsSnapshot() => null;

    /// <summary>Applies a change from the page. <paramref name="key"/> names a field of <see cref="SettingsSnapshot"/>.</summary>
    public virtual void Set(string key, JsonElement value) => throw new InvalidOperationException($"{Name} has no settings");

    /// <summary>Guards a value from the page against the options this device offers.</summary>
    protected static T OneOf<T>(IEnumerable<T> options, T value) =>
        options.Contains(value) ? value : throw new InvalidOperationException($"{value} isn't one of the options");

    /// <summary>True while values are being populated from the device; setters must not write back.</summary>
    protected bool Loading { get; private set; }

    public async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Loading = true;
        try
        {
            Status = null;
            await LoadCoreAsync();
            IsLoaded = true;
        }
        catch (Exception ex)
        {
            Status = Describe(ex);
            Log.Warn($"Load {Name}: {ex.Message}");
        }
        finally
        {
            Loading = false;
            IsBusy = false;
        }
    }

    protected abstract Task LoadCoreAsync();

    /// <summary>
    /// Runs a device write unless values are being loaded; reports failures in <see cref="Status"/>.
    /// <paramref name="target"/> names the state the write sends in full, so a newer success of it covers this write.
    /// </summary>
    protected async void Apply(string target, Func<Task> write, string what, Action undo)
    {
        if (Loading) return;
        if (_debouncers.TryGetValue(target, out var timer) && timer.IsEnabled)
        {
            timer.Stop();
            undo += ((PendingWrite)timer.Tag!).Undo;
        }
        await _rollback.RunAsync(target, what, write, () => UndoWithoutWriting(undo));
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
        if (!_debouncers.TryGetValue(target, out var timer))
        {
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delayMs) };
            _debouncers[target] = timer;
        }
        var undoBurst = timer.IsEnabled ? undo + ((PendingWrite)timer.Tag!).Undo : undo;
        timer.Stop();
        timer.Tag = new PendingWrite(target, write, what, undoBurst);
        timer.Tick -= OnDebounceTick;
        timer.Tick += OnDebounceTick;
        timer.Start();
    }

    void OnDebounceTick(object? sender, EventArgs e)
    {
        var timer = (DispatcherTimer)sender!;
        timer.Stop();
        var (target, write, what, undo) = (PendingWrite)timer.Tag!;
        Apply(target, write, what, undo);
    }

    sealed record PendingWrite(string Target, Func<Task> Write, string What, Action Undo);

    protected static string Describe(Exception ex) => ex switch
    {
        DeviceGoneException => "device disconnected",
        TimeoutException t => t.Message,
        _ => ex.Message,
    };
}

public sealed class UnsupportedViewModel(Peripheral device) : DeviceViewModel(device)
{
    protected override Task LoadCoreAsync() => Task.CompletedTask;
}
