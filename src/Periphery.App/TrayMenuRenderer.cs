using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace Periphery.App;

/// <summary>Draws the tray menu in the flyout's dark palette (Web/flyout.css).</summary>
sealed class TrayMenuRenderer : Forms.ToolStripRenderer
{
    static readonly Color Panel = ColorTranslator.FromHtml("#131E33");
    static readonly Color Text = ColorTranslator.FromHtml("#F4F7FC");
    static readonly Color Sub = ColorTranslator.FromHtml("#8C99B3");
    static readonly Color AccentLight = ColorTranslator.FromHtml("#7DB2FF");
    // --stroke and the .hbtn.on fill, blended over Panel: GDI menus have no alpha.
    static readonly Color Stroke = ColorTranslator.FromHtml("#323B4D");
    static readonly Color Hover = ColorTranslator.FromHtml("#1D3764");

    public static void Apply(Forms.ContextMenuStrip menu)
    {
        menu.Renderer = new TrayMenuRenderer();
        menu.BackColor = Panel;
        menu.ForeColor = Text;
        // Per open, so it follows DeviceDpi like the item text does.
        menu.Opening += (_, _) => menu.Padding = new Forms.Padding(menu.LogicalToDeviceUnits(4));
        menu.HandleCreated += (_, _) => UseRoundCorners(menu.Handle);
    }

    protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e) => e.Graphics.Clear(Panel);

    protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e) { }

    protected override void OnRenderImageMargin(Forms.ToolStripRenderEventArgs e) { }

    protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        var strip = e.ToolStrip!;
        int inset = strip.LogicalToDeviceUnits(2), radius = strip.LogicalToDeviceUnits(8);
        var r = new Rectangle(inset, 0, e.Item.Width - 2 * inset, e.Item.Height);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var fill = new SolidBrush(Hover);
        e.Graphics.FillRoundedRectangle(fill, r, new Size(radius, radius));
    }

    protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Text : Sub;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e)
    {
        var r = e.ImageRectangle;
        float s = r.Width / 16f;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(AccentLight, 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        e.Graphics.DrawLines(pen, [
            new PointF(r.X + 3.5f * s, r.Y + 8.5f * s),
            new PointF(r.X + 6.5f * s, r.Y + 11.5f * s),
            new PointF(r.X + 12.5f * s, r.Y + 4.5f * s),
        ]);
    }

    protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
    {
        int y = e.Item.Height / 2, inset = e.ToolStrip!.LogicalToDeviceUnits(8);
        using var pen = new Pen(Stroke);
        e.Graphics.DrawLine(pen, inset, y, e.Item.Width - inset, y);
    }

    /// <summary>Rounds the popup like Windows 11's own menus and the flyout.</summary>
    static void UseRoundCorners(IntPtr hwnd)
    {
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_BORDER_COLOR = 34, DWMWCP_ROUNDSMALL = 3;
        int round = DWMWCP_ROUNDSMALL, border = ColorTranslator.ToWin32(Stroke);
        _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        _ = DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
