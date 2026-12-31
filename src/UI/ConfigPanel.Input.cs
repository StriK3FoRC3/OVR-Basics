// ConfigPanel input: pointer (hover with its 100 ms fade, press bob, click on release, hold repeat, drag), wheel, keys and the typing hook. The desktop window and the VR dashboard call the same methods.
using System.Drawing.Drawing2D;

namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    /// <summary>Hover opacity ramps from 90 to 220 (of 255) in this many milliseconds (design 6.5).</summary>
    internal const int HoverFadeMs = 100;
    /// <summary>A held stepper repeats after this delay, then every <see cref="RepeatMs"/>, twice as fast again every <see cref="RepeatSpeedUpMs"/> held.</summary>
    internal const int RepeatDelayMs = 300, RepeatMs = 90, RepeatSpeedUpMs = 3000, MaxRepeatsPerTick = 200;

    private PointF pointer;
    private bool pointerInside, pressInVr;
    private Rectangle hoverBounds, pressedBounds, repeatBounds;
    private double hoverMs = HoverFadeMs, repeatAt, repeatStart;
    /// <summary>A page that takes keys or typed text sets these while it draws (they are cleared with every redraw).</summary>
    private Func<Keys, bool>? pageKeyDown;
    private Func<char, bool>? pageKeyPress;
    private Action<string?>? pageText;
    /// <summary>The move and release handlers of the target that was pressed: they keep running when a redraw moved the target away (a scrolling list, a dragged button).</summary>
    private Action<PointF>? captureMove, captureUp;

    private HitTarget? TargetAt(PointF p)
    {
        int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y);
        for (int i = targets.Count - 1; i >= 0; i--)
            if (targets[i].Bounds.Contains(x, y)) return targets[i];
        return null;
    }

    private HitTarget? FindTarget(Rectangle bounds)
    {
        if (bounds.IsEmpty) return null;
        for (int i = targets.Count - 1; i >= 0; i--)
            if (targets[i].Bounds == bounds) return targets[i];
        return null;
    }

    /// <summary>True while the pointer is held on a control (a drag or a repeat or a click that waits for its release).</summary>
    internal bool Pressing => !pressedBounds.IsEmpty;

    private void SetHover(Rectangle bounds)
    {
        if (bounds == hoverBounds) return;
        hoverBounds = bounds;
        hoverMs = 0;
        hoverDirty = true;
    }

    private void RefreshHover() => SetHover(pointerInside && !HoverSuppressed && TargetAt(pointer) is { } target ? target.Bounds : Rectangle.Empty);

    public void PointerMove(PointF panelPx)
    {
        pointer = panelPx;
        pointerInside = true;
        if (!pressedBounds.IsEmpty && FindTarget(pressedBounds) is { Drag: { } drag }) drag(panelPx.X);
        captureMove?.Invoke(panelPx);
        SetHover(HoverSuppressed ? Rectangle.Empty : TargetAt(panelPx)?.Bounds ?? Rectangle.Empty);
    }

    /// <summary>A press (mouse button down, or the VR trigger) at a panel position. <paramref name="inVr"/> says the VR pointer did it (a text field then asks for the SteamVR keyboard).
    /// <paramref name="clicks"/> (2 = double-click) and <paramref name="shift"/> are the mouse's, for selecting in a text field.</summary>
    public void PointerDown(PointF panelPx, bool inVr = false, int clicks = 1, bool shift = false)
    {
        if (!inVr) KeyboardFocusGained();
        Render();
        pointer = panelPx;
        pointerInside = true;
        pressedBounds = Rectangle.Empty;
        captureMove = captureUp = null;
        textDrag = false;
        var target = TargetAt(panelPx);
        PressElsewhere(target);
        if (target is null) return;
        pressedBounds = target.Bounds;
        pressInVr = inVr;
        (captureMove, captureUp) = (target.DragAt, target.Released);
        if (!inVr && target.Field is { } field && PressTextField(field, panelPx, clicks, shift)) return; // a text field does not bob under the mouse
        if (target.Bobs)
        {
            if (bobTarget != target.Bounds) bobSpring.Reset();
            bobTarget = target.Bounds;
            bobSpring.Press();
            dirty = true;
        }
        target.Drag?.Invoke(panelPx.X);
        if (target.Press is null) return;
        if (target.Repeats) (repeatBounds, repeatStart, repeatAt) = (target.Bounds, timeMs, timeMs + RepeatDelayMs);
        target.Press();
    }

    /// <summary>The release: a click runs when it is still on the control that was pressed.</summary>
    public void PointerUp(PointF panelPx)
    {
        repeatBounds = Rectangle.Empty;
        var was = pressedBounds;
        var released = captureUp;
        pressedBounds = Rectangle.Empty;
        captureMove = captureUp = null;
        if (was.IsEmpty) return;
        Render();
        pointer = panelPx;
        released?.Invoke(panelPx);
        if (TargetAt(panelPx) is { Click: { } click } target && target.Bounds == was) click();
    }

    /// <summary>The pointer left the panel (not held).</summary>
    public void PointerLeave()
    {
        pointerInside = false;
        SetHover(Rectangle.Empty);
    }

    /// <summary>A wheel turn over the panel: <paramref name="notches"/> positive = up. Scrolls a page that has a scrolling list.</summary>
    public void Wheel(int notches)
    {
        if (notches != 0 && ScrollMax > 0) scroll.Wheel(notches, ScrollMax);
    }

    /// <summary>Time between repeats of a held stepper: 90 ms, halved after 3 s held, again after 6 s and so on.</summary>
    internal static double RepeatIntervalMs(double heldMs)
    {
        int doublings = heldMs <= RepeatSpeedUpMs ? 0 : (int)Math.Min(30, (heldMs - 1) / RepeatSpeedUpMs);
        return RepeatMs / (double)(1L << doublings);
    }

    private void RepeatStep()
    {
        if (repeatBounds.IsEmpty || timeMs < repeatAt) return;
        for (int repeats = 0; repeatAt <= timeMs; repeats++)
        {
            if (repeats == MaxRepeatsPerTick) { repeatAt = timeMs; break; }
            Render();
            if (FindTarget(repeatBounds) is not { Press: { } press }) { repeatBounds = Rectangle.Empty; return; }
            press();
            repeatAt += RepeatIntervalMs(repeatAt - repeatStart);
        }
    }

    /// <summary>A key went down (desktop). True when the panel used it (the window then swallows it).</summary>
    public bool KeyDown(Keys keyData)
    {
        KeyboardFocusGained();
        Render();
        return pageKeyDown?.Invoke(keyData) ?? false;
    }

    /// <summary>A typed character (desktop). True when the panel used it.</summary>
    public bool KeyPress(char key)
    {
        KeyboardFocusGained();
        Render();
        return pageKeyPress?.Invoke(key) ?? false;
    }

    /// <summary>The SteamVR keyboard closed: the text typed, or null when it was closed without text. Answers a <see cref="TextInputRequested"/>.</summary>
    public void SubmitText(string? text)
    {
        Render();
        pageText?.Invoke(text);
    }

    /// <summary>Asks the host for the SteamVR keyboard. False when it was not a VR press or nobody listens (typing then does not start).</summary>
    private bool RequestText(TextRequest request)
    {
        if (!pressInVr || TextInputRequested is null) return false;
        TextInputRequested(request);
        return true;
    }

    // ---- Hover drawing (design 4.11 / 6.5): on top of the finished page, the page itself is not redrawn when the pointer moves ----

    private void DrawHover(Graphics g)
    {
        if (FindTarget(hoverBounds) is not { } target) return;
        int opacity = 90 + (int)Math.Min(HoverFadeMs, hoverMs) * 130 / HoverFadeMs;
        float scale = Math.Min(1f, opacity / 220f);
        var shape = Rectangle.Inflate(target.Shape, -target.Inset, -target.Inset);
        int radius = Math.Min(target.Radius, Math.Min(shape.Width, shape.Height) / 2);
        using (Bob(g, target.Bounds, target.Shape))
        {
            if (target.Destructive)
            {
                InterfaceStyle.FillRounded(g, shape, radius, Color.FromArgb((int)(210 * scale), 210, 36, 48));
                using (var path = InterfaceStyle.Rounded(RectangleF.Inflate(shape, -.5f, -.5f), Math.Max(1, radius - .5f)))
                using (var edge = new Pen(Color.FromArgb((int)(220 * scale), 210, 36, 48), 1))
                    g.DrawPath(edge, path);
                target.Content?.Invoke(g);
            }
            else
            {
                InterfaceStyle.FillRounded(g, shape, radius, Color.FromArgb((int)(23 * scale), Color.White));
                RingRounded(g, shape, radius, Color.FromArgb((int)(255 * scale), InterfaceStyle.AccentBright));
            }
        }
    }
}
