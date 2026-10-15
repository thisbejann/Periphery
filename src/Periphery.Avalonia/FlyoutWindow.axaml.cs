using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Periphery.App.ViewModels;

namespace Periphery.Avalonia;

public static class Converters
{
    public static readonly IValueConverter HexToBrush = new FuncValueConverter<string, IBrush>(hex => Brush.Parse(hex!));

    /// <summary>A soft pool of the device's colour, fading to nothing at the edge.</summary>
    public static readonly IValueConverter Glow = new FuncValueConverter<Color, IBrush>(tint => new RadialGradientBrush
    {
        GradientStops = { new GradientStop(tint, 0), new GradientStop(Color.FromArgb(0, tint.R, tint.G, tint.B), 1) },
    });
}

/// <summary>Borderless panel anchored above the notification area; hides when it loses focus.</summary>
public partial class FlyoutWindow : Window
{
    static readonly Easing EaseOut = new SplineEasing(0.23, 1, 0.32, 1);
    static readonly Easing EaseDrawer = new SplineEasing(0.32, 0.72, 0, 1);

    readonly MainViewModel _main;
    long _hiddenAt;

    public FlyoutWindow() : this(null!) { }

    public FlyoutWindow(MainViewModel main)
    {
        InitializeComponent();
        _main = main;
        DataContext = main;
        if (Environment.GetCommandLineArgs().Contains("--acrylic"))
        {
            TransparencyLevelHint = [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Transparent];
            Surface.Opacity = 0.75;
        }
        if (main is null) return;
        main.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MainViewModel.Selected)) return;
            Scroller.Offset = default;
            if (IsVisible) Dispatcher.UIThread.Post(() => RevealCards(distance: 6, durationMs: 180, staggerMs: 35), DispatcherPriority.Background);
        };
        Deactivated += (_, _) => HideFlyout();
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape) HideFlyout();
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>True right after a focus-loss hide, so the tray click that caused it doesn't reopen us.</summary>
    public bool JustHidden => Environment.TickCount64 - _hiddenAt < 300;

    public void ShowFlyout()
    {
        var screen = Screens.Primary!;
        var area = screen.WorkingArea;
        double scale = screen.Scaling;
        Height = Math.Min(724, area.Height / scale);
        Position = new PixelPoint(area.Right - (int)Math.Round(Width * scale), area.Bottom - (int)Math.Round(Height * scale));

        bool wasVisible = IsVisible;
        Show();
        Activate();
        if (!wasVisible)
        {
            Reveal(Panel, distance: 20, durationMs: 300, delayMs: 0, EaseDrawer);
            Dispatcher.UIThread.Post(() => RevealCards(distance: 8, durationMs: 240, staggerMs: 40, startMs: 60), DispatcherPriority.Background);
        }
        _ = _main.OnShownAsync();
    }

    public void HideFlyout()
    {
        _hiddenAt = Environment.TickCount64;
        Hide();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown) return;
        e.Cancel = true;
        HideFlyout();
    }

    void RevealCards(double distance, int durationMs, int staggerMs, int startMs = 0)
    {
        int i = 0;
        foreach (var card in DeviceContent.GetVisualDescendants().OfType<Border>()
                     .Where(b => b.IsEffectivelyVisible && (b.Classes.Contains("card") || b.Classes.Contains("tile") || b.Classes.Contains("hero"))))
            Reveal(card, distance, durationMs, startMs + i++ * staggerMs, EaseOut);
    }

    /// <summary>Fades an element in while it rises <paramref name="distance"/> px into place.</summary>
    static void Reveal(Visual element, double distance, int durationMs, int delayMs, Easing ease)
    {
        if (element.RenderTransform is not TranslateTransform) element.RenderTransform = new TranslateTransform();
        var animation = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(durationMs),
            Delay = TimeSpan.FromMilliseconds(delayMs),
            Easing = ease,
            FillMode = FillMode.Backward,
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(OpacityProperty, 0d), new Setter(TranslateTransform.YProperty, distance) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(OpacityProperty, 1d), new Setter(TranslateTransform.YProperty, 0d) } },
            },
        };
        _ = animation.RunAsync(element);
    }

    void OnClose(object? sender, RoutedEventArgs e) => HideFlyout();

    void OnBrightnessStep(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: KeyboardViewModel keyboard, Tag: string step })
            keyboard.Brightness = Math.Clamp(keyboard.Brightness + int.Parse(step), 0, 4);
    }

    /// <summary>Text boxes commit on Enter as well as on focus loss.</summary>
    void OnCommitOnEnter(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox box) BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty)?.UpdateSource();
    }
}
