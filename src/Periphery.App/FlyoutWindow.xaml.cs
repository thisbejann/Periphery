using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Periphery.App.ViewModels;

namespace Periphery.App;

/// <summary>Borderless panel anchored above the notification area; hides when it loses focus.</summary>
public partial class FlyoutWindow : Window
{
    readonly MainViewModel _main;
    long _hiddenAt;

    public FlyoutWindow(MainViewModel main)
    {
        InitializeComponent();
        _main = main;
        DataContext = main;
        main.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Selected)) Scroller.ScrollToTop();
        };
    }

    /// <summary>True right after a focus-loss hide, so the tray click that caused it doesn't reopen us.</summary>
    public bool JustHidden => Environment.TickCount64 - _hiddenAt < 300;

    public void ShowFlyout()
    {
        var area = SystemParameters.WorkArea;
        Height = Math.Min(700, area.Height - 24);
        Left = area.Right - Width - 12;
        Top = area.Bottom - Height - 12;
        Show();
        Activate();
        _ = _main.OnShownAsync();
    }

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
