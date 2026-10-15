using System.Windows.Media;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Periphery.Core;
using Periphery.Core.Devices;
using Periphery.Core.Hid;

namespace Periphery.App.ViewModels;

/// <summary>Base for a device tab: load/apply plumbing, status line, and change suppression while loading.</summary>
public abstract partial class DeviceViewModel(Peripheral device) : ObservableObject
{
    readonly Dictionary<string, DispatcherTimer> _debouncers = [];

    public Peripheral Device { get; } = device;
    public string Id => Device.Id;
    public string Name => Device.Name;
    public string Detail => Device.Detail;
    public PeripheralKind Kind => Device.Kind;

    public string Glyph => Kind switch
    {
        PeripheralKind.Mouse => "",
        PeripheralKind.Keyboard => "",
        _ => "",
    };

    /// <summary>Short text under the tab icon, e.g. battery level.</summary>
    [ObservableProperty] public partial string? Badge { get; set; }
    [ObservableProperty] public partial string? Status { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial bool IsLoaded { get; set; }

    /// <summary>Product shot for the header, when we ship one for this model and colourway.</summary>
    [ObservableProperty] public partial ImageSource? Picture { get; set; }
    /// <summary>The colourway's name, e.g. "Phantom Orange".</summary>
    [ObservableProperty] public partial string? Finish { get; set; }
    /// <summary>The device's own colour; the light behind it in the header takes this hue.</summary>
    [ObservableProperty] public partial Color Tint { get; set; } = AccentTint;
    /// <summary>Tilt of the product shot in the header; mice are posed at an angle, headsets upright.</summary>
    public virtual double PictureAngle => 0;

    static readonly Color AccentTint = Color.FromRgb(0x3B, 0x82, 0xF6);

    /// <summary>
    /// Shows a colourway in the header: its name, its picture from Assets/<paramref name="folder"/>/ (or none),
    /// and its swatch as the light's colour.
    /// </summary>
    protected void ShowSkin(string name, string swatch, string folder, string? image)
    {
        Finish = name;
        Picture = image is not null ? LoadPicture($"{folder}/{image}") : null;
        var colour = (Color)ColorConverter.ConvertFromString(swatch);
        // Black, white and silver shells would cast a grey or white glow; keep the accent blue for those.
        int max = Math.Max(colour.R, Math.Max(colour.G, colour.B)), min = Math.Min(colour.R, Math.Min(colour.G, colour.B));
        Tint = max - min > 60 ? colour : AccentTint;
    }

    /// <summary>Back to the generic header, for when the vendor app no longer reports a colourway we know.</summary>
    protected void ClearSkin()
    {
        Finish = null;
        Picture = null;
        Tint = AccentTint;
    }

    static readonly Dictionary<string, ImageSource> Pictures = [];

    static ImageSource LoadPicture(string path)
    {
        if (Pictures.TryGetValue(path, out var cached)) return cached;
        var bitmap = new BitmapImage(new Uri($"pack://application:,,,/Assets/{path}.png"));
        bitmap.Freeze();
        return Pictures[path] = bitmap;
    }

    /// <summary>True while values are being populated from the device; setters must not write back.</summary>
    protected bool Loading { get; private set; }

    [RelayCommand]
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

    /// <summary>Runs a device write unless values are being loaded; reports failures in <see cref="Status"/>.</summary>
    protected async void Apply(Func<Task> write, string what)
    {
        if (Loading) return;
        try
        {
            await write();
            Status = null;
        }
        catch (Exception ex)
        {
            Status = $"Couldn't apply {what}: {Describe(ex)}";
            Log.Warn($"Apply {what} on {Name}: {ex}");
        }
    }

    /// <summary>Like <see cref="Apply"/> but coalesces rapid changes (slider drags) per key.</summary>
    protected void ApplyDebounced(string key, Func<Task> write, string what, int delayMs = 250)
    {
        if (Loading) return;
        if (!_debouncers.TryGetValue(key, out var timer))
        {
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delayMs) };
            _debouncers[key] = timer;
        }
        timer.Stop();
        timer.Tag = (write, what);
        timer.Tick -= OnDebounceTick;
        timer.Tick += OnDebounceTick;
        timer.Start();
    }

    void OnDebounceTick(object? sender, EventArgs e)
    {
        var timer = (DispatcherTimer)sender!;
        timer.Stop();
        var (write, what) = ((Func<Task>, string))timer.Tag!;
        Apply(write, what);
    }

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
