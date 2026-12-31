// PanelView: the control that shows the config panel picture stretched over the whole client area (like the picture box of OVR Space Control) and turns mouse input into panel pixels.
using System.Drawing.Drawing2D;

namespace OvrBasics;

internal sealed class PanelView : Control
{
    private readonly ConfigPanel panel;

    public PanelView(ConfigPanel panel)
    {
        this.panel = panel;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = InterfaceStyle.Background;
    }

    /// <summary>Where the picture is drawn: the whole client area. The window is fixed at 822 x 566 (at 100 % DPI), the panel's own aspect, so nothing is cut or letterboxed.</summary>
    internal static RectangleF Fit(Size client) => new(0, 0, client.Width, client.Height);

    /// <summary>A client point in panel pixels: the point times panel size over client size (the same mapping at every DPI scale; outside the client it lies outside 0..1132 / 0..780).</summary>
    internal static PointF ToPanel(Size client, Point point) =>
        client.Width < 1 || client.Height < 1 ? new PointF(-1, -1) : new PointF(point.X * (float)ConfigPanel.Width / client.Width, point.Y * (float)ConfigPanel.Height / client.Height);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(InterfaceStyle.Background);
        if (ClientSize.Width < 1 || ClientSize.Height < 1) return;
        var picture = panel.Render();
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(picture, Fit(ClientSize));
    }

    /// <summary>While a text field is typed in or a shortcut is recorded, Tab, arrows and the like reach the panel instead of moving the focus.</summary>
    protected override bool IsInputKey(Keys keyData) => panel.WantsKeys || base.IsInputKey(keyData);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        panel.PointerMove(ToPanel(ClientSize, e.Location));
        Cursor = panel.OverTextField ? Cursors.IBeam : panel.OverControl ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        Capture = true;
        panel.PointerDown(ToPanel(ClientSize, e.Location), clicks: e.Clicks, shift: ModifierKeys.HasFlag(Keys.Shift));
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        Capture = false;
        panel.PointerUp(ToPanel(ClientSize, e.Location));
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!Capture) panel.PointerLeave();
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        panel.Wheel(e.Delta / 120);
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        panel.KeyboardFocusGained();
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        panel.KeyboardFocusLost(); // a shortcut being recorded stops and the caret hides when the window loses the keyboard
        Invalidate();
    }
}
