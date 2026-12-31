// ConfigPanel: the settings panel. ONE 1132 x 780 bitmap drawn with GDI+; the desktop window shows it and the SteamVR dashboard overlay uploads it unchanged.
// The panel is input driven (PointerMove/Down/Up/Leave, Wheel, KeyDown, KeyPress, Tick) and has no window or OpenVR code of its own.
//
// HOW TO ADD A PAGE, A ROW AND A HIT TARGET
//  Page:       add a value to PanelPage, create ConfigPanel.Page<Name>.cs with a method `private void DrawPage<Name>(Graphics g)`, add one `case` to DrawPage below
//              (and, for a tab page, one entry to TabLabels / TabIcons / TabPages in ConfigPanel.Frame.cs). ConfigPanel.PageLayout.cs and PageButtons.cs are placeholders: replace them.
//  Row:        inside DrawPage<Name> call Card(...) for a card, then the kit rows at Row(card, n) / Half(card, n, right): StepperRow, SwitchRow, ChoiceRow, SegmentRow,
//              ButtonTile, FieldTile, SliderRow, PreviewCard (ConfigPanel.Controls.cs). Rows read the setting through Func/Action, so nothing is cached between frames.
//  Hit target: every kit row registers its own HitTarget while it is drawn (Target(...)), so what is drawn is what answers; there is no second table. A new kind of control
//              calls Target(name, bounds, ...) itself: Click runs on release over the same target, Press on press (Repeats = hold repeat), Drag gets the pointer x while held.
//              A setting change goes through Apply(() => ...): it marks the settings dirty, raises SettingsChanged and redraws.
// A page needs no change in the kit and no new input code.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace OvrBasics;

internal enum PanelPage { Layout, Buttons, Look, Accent, Shortcut, Settings, Icon }

/// <summary>What the SteamVR keyboard has to ask for (see <see cref="ConfigPanel.TextInputRequested"/>).</summary>
internal readonly record struct TextRequest(string Field, string Current, int MaxLength, string Description);

/// <summary>One thing that answers the pointer: registered by the control that draws it, so drawing and hit testing never disagree.</summary>
internal sealed class HitTarget
{
    public required string Name { get; init; }
    /// <summary>The area that answers.</summary>
    public Rectangle Bounds { get; init; }
    /// <summary>The visible shape the hover ring and the press bob follow (Bounds minus <see cref="Inset"/>).</summary>
    public Rectangle Shape { get; init; }
    public int Radius { get; init; } = 12;
    public int Inset { get; init; }
    public bool Destructive { get; init; }
    public bool Bobs { get; init; } = true;
    /// <summary>Runs on release over the same target.</summary>
    public Action? Click { get; init; }
    /// <summary>Runs on press; with <see cref="Repeats"/> again while held.</summary>
    public Action? Press { get; init; }
    public bool Repeats { get; init; }
    /// <summary>Gets the pointer x (panel px) on press and while held.</summary>
    public Action<float>? Drag { get; init; }
    /// <summary>Gets the pointer position while held (after the press), also when a redraw moved this target away.</summary>
    public Action<PointF>? DragAt { get; init; }
    /// <summary>Runs on release wherever the pointer is (before <see cref="Click"/>).</summary>
    public Action<PointF>? Released { get; init; }
    /// <summary>The card the target sits in (empty for the frame and the page buttons).</summary>
    public Rectangle Card { get; set; }
    /// <summary>A destructive tile turns red on hover; this redraws its icon and label on top of the red.</summary>
    public Action<Graphics>? Content { get; set; }
    /// <summary>Set on a text field (see <see cref="TextSpot"/>).</summary>
    public TextSpot? Field { get; set; }
}

internal sealed partial class ConfigPanel : IDisposable
{
    public const int Width = 1132, Height = 780;
    internal const int ControlTextSize = 20;

    private readonly SettingsStore store;
    private readonly OpenVrLink link;
    private readonly Bitmap frame = new(Width, Height, PixelFormat.Format32bppArgb);
    private readonly Bitmap pageFrame = new(Width, Height, PixelFormat.Format32bppArgb);
    private readonly PressSpring bobSpring = new();
    private readonly List<HitTarget> targets = [];
    private readonly SmoothScroll scroll = new();
    private bool dirty = true, hoverDirty = true;
    private double timeMs;

    private AppSettings S => store.Current;

    public ConfigPanel(SettingsStore store, OpenVrLink link)
    {
        this.store = store;
        this.link = link;
        if (store.BadBackup is { } bad) ShowMessage($"The settings file could not be read. A copy was kept as {bad}.", error: true);
    }

    // ---- Public surface ----

    /// <summary>A setting changed (already written to the settings and marked dirty): the watch and the dashboard redraw from it.</summary>
    public event Action? SettingsChanged;
    /// <summary>The "Reset watch position" button was pressed: the host puts the watch back at its default pose.</summary>
    public event Action? ResetPoseRequested;
    /// <summary>A text field was selected with the VR pointer: the host opens the SteamVR keyboard and answers with <see cref="SubmitText"/> (null = closed without text). On the desktop typing goes through KeyDown / KeyPress.</summary>
    public event Action<TextRequest>? TextInputRequested;

    /// <summary>"Browse" of a Program button was pressed in the desktop window (argument: the button Id): the window shows a file dialog and answers with <see cref="SetProgramPath"/>.</summary>
    public event Action<string>? BrowseRequested;
    /// <summary>"Add image" on the Button icon page was pressed in the desktop window (argument: the button Id): the window shows a file dialog and answers with <see cref="SetIconFromFile"/>.</summary>
    public event Action<string>? IconBrowseRequested;
    /// <summary>"Test" was pressed (argument: the button Id): the host runs the button once and shows the result with <see cref="ShowMessage"/>.</summary>
    public event Action<string>? TestRequested;

    /// <summary>The host supplies live clock and battery data for the preview; null = a sample (time now, HMD 87 %, L 54 %, R 18 %, T1 72 %).</summary>
    public Func<WatchInfoState>? LiveInfo { get; set; }

    /// <summary>The page that is shown. The app starts on Layout, the first tab.</summary>
    public PanelPage Page { get; private set; } = PanelPage.Layout;

    /// <summary>True while the pointer is over something that answers (the desktop shows a hand).</summary>
    public bool OverControl => !hoverBounds.IsEmpty;

    /// <summary>True while real keys matter to the panel (a text field is being typed in, or a shortcut is being recorded): the window then also passes Tab, arrows and the like.</summary>
    public bool WantsKeys => typingField != TypingField.None || hexEdit is not null || recording;

    /// <summary>True when <see cref="Render"/> would draw something new.</summary>
    public bool NeedsRedraw => dirty || hoverDirty;

    /// <summary>The panel picture. The same bitmap every time; it is only redrawn when something changed. Do not dispose it.</summary>
    public Bitmap Render()
    {
        if (dirty) { PaintPage(); dirty = false; hoverDirty = true; }
        if (hoverDirty) { Composite(); hoverDirty = false; PictureVersion++; }
        return frame;
    }

    /// <summary>Counts the pictures <see cref="Render"/> drew. The desktop window and the dashboard both show the one bitmap: each compares this with the version it showed last, whoever rendered.</summary>
    public int PictureVersion { get; private set; }

    /// <summary>Forces a redraw (the accent changed elsewhere).</summary>
    public void Invalidate() { dirty = true; previewDirty = true; }

    public void ShowPage(PanelPage page)
    {
        if (page == Page) return;
        if (Page == PanelPage.Accent) EndHexTyping(false);
        EndFieldTyping();
        Page = page;
        litSeen.Clear();
        resetLookArmed = false;
        discardPrompt = false;
        armed = null;
        layoutDrag = null;
        recording = false;
        ShowMessage(null);
        scroll.To(0, 0, false);
        dirty = true;
    }

    /// <summary>Moves everything on by <paramref name="seconds"/>: press bob, hover fade, stepper repeat, live preview. True when <see cref="Render"/> has work.</summary>
    public bool Tick(double seconds)
    {
        seconds = Math.Clamp(seconds, 0, .25);
        DrainImports();
        timeMs += seconds * 1000;
        TickText();
        if (bobSpring.Active) { bobSpring.Step((float)Math.Min(seconds, .1)); dirty = true; }
        if (hoverMs < HoverFadeMs && !hoverBounds.IsEmpty) { hoverMs = Math.Min(HoverFadeMs, hoverMs + seconds * 1000); hoverDirty = true; }
        RepeatStep();
        if (resetLookArmed && timeMs > resetLookUntil) { resetLookArmed = false; dirty = true; }
        if (armed is not null && timeMs > armedUntil) { armed = null; dirty = true; }
        if (messageUntil > 0 && timeMs > messageUntil) { message = null; messageUntil = 0; dirty = true; }
        scroll.Advance(ScrollMax);
        if (scroll.Pixels != shownScroll) { shownScroll = scroll.Pixels; dirty = true; }
        if ((link.Vr is not null) != shownConnected || link.Status != shownStatus) dirty = true;
        CheckPreviewInfo();
        if (Page == PanelPage.Settings && AdbSnapshotGet is { } adb && !ReferenceEquals(adb(), shownAdb)) dirty = true; // a new ADB read arrived: redraw the status line
        return NeedsRedraw;
    }

    /// <summary>The targets of the last drawn page (self tests).</summary>
    internal IReadOnlyList<HitTarget> HitTargets { get { Render(); return targets; } }
    /// <summary>The cards of the last drawn page (self tests).</summary>
    internal IReadOnlyList<Rectangle> CardRects { get { Render(); return cardRects; } }

    private readonly List<Rectangle> cardRects = [];
    private int shownScroll;
    private bool shownConnected;
    private string? shownStatus;
    /// <summary>How far the page can scroll (0 = no scrolling). A page that scrolls sets it while it draws.</summary>
    private int ScrollMax;

    public void Dispose()
    {
        frame.Dispose();
        pageFrame.Dispose();
        previewBitmap?.Dispose();
        ClearTextCache();
    }

    /// <summary>The message line of the footer (errors, hints). null clears it. A hint goes away after 9 seconds; an error stays until the next message or a page change.</summary>
    public void ShowMessage(string? text, bool error = false)
    {
        message = text;
        messageIsError = error;
        messageUntil = text is null || error ? 0 : timeMs + 9000; // 0 = does not expire
        dirty = true;
    }

    private string? message;
    private bool messageIsError;
    private double messageUntil;

    // ---- Drawing the page ----

    private void PaintPage()
    {
        InterfaceStyle.SetAccent(S.AccentColor1, S.AccentColor2);
        targets.Clear();
        cardRects.Clear();
        pageKeyDown = null;
        pageKeyPress = null;
        pageText = null;
        textView = null;
        currentCard = Rectangle.Empty;
        suppressTargets = false;
        ScrollMax = 0;
        shownConnected = link.Vr is not null;
        shownStatus = link.Status;
        using var g = Graphics.FromImage(pageFrame);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        DrawBackdrop(g);
        DrawHeader(g);
        DrawTabs(g);
        DrawFooter(g);
        currentCard = Rectangle.Empty;
        switch (Page)
        {
            case PanelPage.Layout: DrawPageLayout(g); break;
            case PanelPage.Buttons: DrawPageButtons(g); break;
            case PanelPage.Look: DrawPageLook(g); break;
            case PanelPage.Accent: DrawPageAccent(g); break;
            case PanelPage.Shortcut: DrawPageShortcut(g); break;
            case PanelPage.Settings: DrawPageSettings(g); break;
            case PanelPage.Icon: DrawPageIcon(g); break;
        }
        suppressTargets = false;
        RefreshHover();
    }

    private void Composite()
    {
        using var g = Graphics.FromImage(frame);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImageUnscaled(pageFrame, 0, 0);
        g.CompositingMode = CompositingMode.SourceOver;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        DrawHover(g);
    }
}

// Test hooks.
internal sealed partial class ConfigPanel
{
    internal AppSettings SettingsForTest => S;
    internal string? MessageForTest => message;
    internal bool BobActiveForTest => bobSpring.Active;
    internal bool SettingsStoreDirtyForTest => store.Dirty;
    internal string? SelectedIdForTest => Selected?.Id;
    internal int ScrollPixelsForTest => scroll.Pixels;
}
