using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Periphery.App;

/// <summary>
/// CSS-style cubic-bezier easing, so XAML storyboards can use the same strong curves as the web
/// (WPF's built-in eases are too weak for UI). Used with the default EasingMode.EaseIn, which
/// passes <see cref="EaseInCore"/> through unchanged.
/// </summary>
public sealed class CubicBezierEase : EasingFunctionBase
{
    public double X1 { get; set; }
    public double Y1 { get; set; }
    public double X2 { get; set; } = 1;
    public double Y2 { get; set; } = 1;

    protected override double EaseInCore(double t)
    {
        if (t <= 0) return 0;
        if (t >= 1) return 1;
        // Solve x(s) = t for s with Newton's method, falling back to bisection.
        double s = t;
        for (int i = 0; i < 8; i++)
        {
            double x = Bezier(s, X1, X2) - t;
            if (Math.Abs(x) < 1e-5) return Bezier(s, Y1, Y2);
            double dx = Slope(s, X1, X2);
            if (Math.Abs(dx) < 1e-6) break;
            s -= x / dx;
        }
        double lo = 0, hi = 1;
        s = t;
        while (hi - lo > 1e-5)
        {
            if (Bezier(s, X1, X2) < t) lo = s; else hi = s;
            s = (lo + hi) / 2;
        }
        return Bezier(s, Y1, Y2);
    }

    static double Bezier(double s, double p1, double p2) =>
        3 * (1 - s) * (1 - s) * s * p1 + 3 * (1 - s) * s * s * p2 + s * s * s;

    static double Slope(double s, double p1, double p2) =>
        3 * (1 - s) * (1 - s) * p1 + 6 * (1 - s) * s * (p2 - p1) + 3 * s * s * (1 - p2);

    protected override Freezable CreateInstanceCore() => new CubicBezierEase();
}

/// <summary>Code-driven motion: the flyout entrance, staggered card reveals, the tab indicator.</summary>
public static class Motion
{
    /// <summary>Strong ease-out for things entering.</summary>
    public static readonly IEasingFunction EaseOut = Frozen(new CubicBezierEase { X1 = 0.23, Y1 = 1, X2 = 0.32, Y2 = 1 });
    /// <summary>Strong ease-in-out for things moving on screen.</summary>
    public static readonly IEasingFunction EaseInOut = Frozen(new CubicBezierEase { X1 = 0.77, Y1 = 0, X2 = 0.175, Y2 = 1 });
    /// <summary>iOS-like drawer curve, for the flyout rising from the taskbar.</summary>
    public static readonly IEasingFunction EaseDrawer = Frozen(new CubicBezierEase { X1 = 0.32, Y1 = 0.72, X2 = 0, Y2 = 1 });

    /// <summary>Windows "Animation effects" setting. When off, keep fades but drop movement.</summary>
    public static bool Reduced => !SystemParameters.ClientAreaAnimation;

    static IEasingFunction Frozen(CubicBezierEase ease)
    {
        ease.Freeze();
        return ease;
    }

    /// <summary>Fades an element in while it rises <paramref name="distance"/> px into place.</summary>
    public static void Reveal(UIElement element, double distance, int durationMs, int delayMs = 0, IEasingFunction? ease = null)
    {
        ease ??= EaseOut;
        var shift = Translate(element);
        var duration = TimeSpan.FromMilliseconds(durationMs);
        var begin = TimeSpan.FromMilliseconds(delayMs);

        // Keyframes hold the start state through the stagger delay, so nothing flashes in place first.
        element.BeginAnimation(UIElement.OpacityProperty, Keyframes(0, 1, begin, duration, ease));

        if (Reduced || distance == 0)
        {
            shift.BeginAnimation(TranslateTransform.YProperty, null);
            shift.Y = 0;
            return;
        }
        shift.BeginAnimation(TranslateTransform.YProperty, Keyframes(distance, 0, begin, duration, ease));
    }

    static DoubleAnimationUsingKeyFrames Keyframes(double from, double to, TimeSpan begin, TimeSpan duration, IEasingFunction ease)
    {
        var anim = new DoubleAnimationUsingKeyFrames { Duration = begin + duration, FillBehavior = FillBehavior.Stop };
        anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(begin)));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(begin + duration), ease));
        return anim;
    }

    /// <summary>Reveals each element in turn, <paramref name="staggerMs"/> apart.</summary>
    public static void Stagger(IEnumerable<UIElement> elements, double distance, int durationMs, int staggerMs, int startMs = 0)
    {
        int i = 0;
        foreach (var element in elements) Reveal(element, distance, durationMs, startMs + i++ * staggerMs);
    }

    /// <summary>Glides a horizontal indicator to a new x/width; retargets smoothly if interrupted.</summary>
    public static void Glide(FrameworkElement indicator, double x, double width, bool animate)
    {
        var shift = Translate(indicator);
        if (!animate || Reduced)
        {
            shift.BeginAnimation(TranslateTransform.XProperty, null);
            indicator.BeginAnimation(FrameworkElement.WidthProperty, null);
            shift.X = x;
            indicator.Width = width;
            return;
        }
        var duration = TimeSpan.FromMilliseconds(260);
        shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, duration) { EasingFunction = EaseInOut });
        indicator.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(width, duration) { EasingFunction = EaseInOut });
    }

    static TranslateTransform Translate(UIElement element)
    {
        if (element.RenderTransform is TranslateTransform { IsFrozen: false } existing) return existing;
        var shift = new TranslateTransform();
        element.RenderTransform = shift;
        return shift;
    }

    // ---- Attached: reveal whenever the element becomes visible (status banners, offline card). ----

    public static readonly DependencyProperty RevealOnShowProperty = DependencyProperty.RegisterAttached(
        "RevealOnShow", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnRevealOnShowChanged));

    public static bool GetRevealOnShow(DependencyObject d) => (bool)d.GetValue(RevealOnShowProperty);
    public static void SetRevealOnShow(DependencyObject d, bool value) => d.SetValue(RevealOnShowProperty, value);

    static void OnRevealOnShowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element) return;
        if (e.NewValue is true) element.IsVisibleChanged += OnVisibleChanged;
        else element.IsVisibleChanged -= OnVisibleChanged;
    }

    static void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is UIElement element) Reveal(element, 4, 200);
    }
}
