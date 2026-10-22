using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Periphery.App.ViewModels;

namespace Periphery.App;

/// <summary>Borderless panel anchored above the notification area; hides when it loses focus.</summary>
public partial class FlyoutWindow : Window
{
    readonly MainViewModel _main;
    long _hiddenAt;
    Rect _indicatorTarget = Rect.Empty;

    public FlyoutWindow(MainViewModel main)
    {
        InitializeComponent();
        _main = main;
        DataContext = main;
        main.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MainViewModel.Selected)) return;
            Scroller.ScrollToTop();
            // Switching devices: the new cards cascade in (quick and short, it happens often).
            if (IsVisible) Dispatcher.BeginInvoke(() => RevealCards(distance: 6, durationMs: 180, staggerMs: 35), DispatcherPriority.Loaded);
        };
        TabList.LayoutUpdated += (_, _) => UpdateTabIndicator();
    }

    /// <summary>True right after a focus-loss hide, so the tray click that caused it doesn't reopen us.</summary>
    public bool JustHidden => Environment.TickCount64 - _hiddenAt < 300;

    public void ShowFlyout()
    {
        // The window is 12px larger than the panel on each side (room for the shadow), so its edge
        // sits flush with the work area and the panel keeps the usual 12px gap.
        var area = SystemParameters.WorkArea;
        Height = Math.Min(724, area.Height);
        Left = area.Right - Width;
        Top = area.Bottom - Height;

        bool wasVisible = IsVisible;
        Show();
        Activate();
        if (!wasVisible)
        {
            // Rises out of the taskbar like the system flyouts; then the cards follow just behind it.
            Motion.Reveal(Panel, distance: 20, durationMs: 300, ease: Motion.EaseDrawer);
            RevealCards(distance: 8, durationMs: 240, staggerMs: 40, startMs: 60);
        }
        _ = _main.OnShownAsync();
    }

    /// <summary>Hides instantly: exits should be faster than entrances, and this one is often a click elsewhere.</summary>
    public void HideFlyout()
    {
        _hiddenAt = Environment.TickCount64;
        Hide();
    }

    /// <summary>Alt+F4 would close the window for good; the tray reuses it, so hide instead.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (Application.Current?.Dispatcher.HasShutdownStarted == true) return;
        e.Cancel = true;
        HideFlyout();
    }

    void RevealCards(double distance, int durationMs, int staggerMs, int startMs = 0)
    {
        DeviceContent.UpdateLayout();
        Motion.Stagger(Cards(DeviceContent), distance, durationMs, staggerMs, startMs);
    }

    static readonly string[] CardStyleKeys = ["Hero", "Tile", "Card"];

    /// <summary>The visible top-level cards, tiles and hero blocks under <paramref name="root"/>, in order.</summary>
    static IEnumerable<UIElement> Cards(DependencyObject root)
    {
        var styles = CardStyleKeys.Select(Application.Current.FindResource).ToHashSet();
        return Walk(root);

        IEnumerable<UIElement> Walk(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is Border { IsVisible: true } border && border.Style is { } style && styles.Contains(style)) yield return border;
                else foreach (var nested in Walk(child)) yield return nested;
            }
        }
    }

    /// <summary>Glides the pill behind the tab list to the selected tab whenever its target moves.</summary>
    void UpdateTabIndicator()
    {
        if (TabList.SelectedItem is null || TabList.ItemContainerGenerator.ContainerFromItem(TabList.SelectedItem) is not FrameworkElement tab
            || !tab.IsVisible)
        {
            TabIndicator.Visibility = Visibility.Collapsed;
            _indicatorTarget = Rect.Empty;
            return;
        }
        var origin = tab.TranslatePoint(new System.Windows.Point(0, 0), (UIElement)TabIndicator.Parent);
        var target = new Rect(origin.X, origin.Y, tab.ActualWidth, tab.ActualHeight);
        if (target == _indicatorTarget) return;

        bool firstPlacement = _indicatorTarget.IsEmpty || TabIndicator.Visibility != Visibility.Visible;
        _indicatorTarget = target;
        TabIndicator.Visibility = Visibility.Visible;
        TabIndicator.Height = target.Height;
        TabIndicator.VerticalAlignment = VerticalAlignment.Top;
        TabIndicator.Margin = new Thickness(0, target.Y, 0, 0);
        Motion.Glide(TabIndicator, target.X, target.Width, animate: !firstPlacement && IsVisible);
    }

    /// <summary>
    /// The ScrollViewer template's scroll bars give their page-step RepeatButtons no accessible name (and the
    /// implicit ScrollBar style doesn't reach them), so name the parts here.
    /// </summary>
    void OnScrollerLoaded(object sender, RoutedEventArgs e)
    {
        var viewer = (ScrollViewer)sender;
        foreach (var part in new[] { "PART_VerticalScrollBar", "PART_HorizontalScrollBar" })
        {
            if (viewer.Template?.FindName(part, viewer) is not ScrollBar bar) continue;
            bar.ApplyTemplate();
            bool vertical = bar.Orientation == Orientation.Vertical;
            AutomationProperties.SetName(bar, vertical ? "Vertical scroll bar" : "Horizontal scroll bar");
            if (bar.Template?.FindName("PART_Track", bar) is not Track track) continue;
            if (track.DecreaseRepeatButton is { } d) AutomationProperties.SetName(d, vertical ? "Page up" : "Page left");
            if (track.IncreaseRepeatButton is { } i) AutomationProperties.SetName(i, vertical ? "Page down" : "Page right");
            if (track.Thumb is { } thumb) AutomationProperties.SetName(thumb, "Scroll position");
        }
    }

    void OnDeactivated(object? sender, EventArgs e) => HideFlyout();

    void OnClose(object sender, RoutedEventArgs e) => HideFlyout();

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) HideFlyout();
    }

    /// <summary>Text boxes commit on Enter as well as on focus loss.</summary>
    void OnCommitOnEnter(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox box)
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }
}
