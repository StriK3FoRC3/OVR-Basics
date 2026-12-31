// ConfigPanel page frame (all pages): backdrop with two glows, header, the four tabs, footer (SteamVR pill and message line).
// Frame: side padding 16; header y 4..64, tabs 68..116, content 126..704, footer 714..766.
using System.Drawing.Drawing2D;

namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    internal const int ContentLeft = 16, ContentRight = Width - 16, ContentTop = 126, FooterTop = 714, FooterHeight = 52;
    private const int TabGap = 10, TabHeight = 48, TabTop = 68;
    private static readonly string[] TabLabels = ["Layout", "Hotkeys", "Look", "Settings"];
    private static readonly GlassIcon[] TabIcons = [GlassIcon.Wrist, GlassIcon.Keyboard, GlassIcon.Palette, GlassIcon.Gear];
    /// <summary>The page each tab opens (Settings is the fourth tab).</summary>
    private static readonly PanelPage[] TabPages = [PanelPage.Layout, PanelPage.Buttons, PanelPage.Look, PanelPage.Settings];
    /// <summary>The four tabs fill ContentLeft..ContentRight: (1100 - 3 * 10) / 4 wide, 10 apart.</summary>
    internal static readonly int TabWidth = (ContentRight - ContentLeft - (TabPages.Length - 1) * TabGap) / TabPages.Length;
    internal static Rectangle TabBounds(int index) => new(ContentLeft + index * (TabWidth + TabGap), TabTop, TabWidth, TabHeight);
    private static readonly Rectangle Logo = new(16, 10, 48, 48);

    /// <summary>The tab that is lit for the current page (-1 = none).</summary>
    private int ActiveTab => Page is PanelPage.Shortcut or PanelPage.Icon ? Array.IndexOf(TabPages, PanelPage.Buttons) : Array.IndexOf(TabPages, SettingsOpen ? PanelPage.Settings : Page); // the Settings tab is lit on the Settings page and its Accent color page

    /// <summary>The page colour with two soft glows: Color 1 at the top right, Color 2 mirrored at the bottom left.</summary>
    private static void DrawBackdrop(Graphics g)
    {
        g.Clear(InterfaceStyle.Background);
        BackdropGlow(g, Width - 82, 62, InterfaceStyle.Accent);
        BackdropGlow(g, 82, Height - 62, InterfaceStyle.Accent2);
    }

    /// <summary>One soft backdrop glow: an ellipse of 1040 x 600 around the centre, fading out to nothing.</summary>
    private static void BackdropGlow(Graphics g, int centerX, int centerY, Color color)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(centerX - 520, centerY - 300, 1040, 600);
        using var brush = new PathGradientBrush(path)
        {
            CenterPoint = new PointF(centerX, centerY),
            CenterColor = Color.FromArgb(41, color),
            SurroundColors = [Color.FromArgb(0, color)]
        };
        g.FillPath(brush, path);
    }

    private static void DrawHeader(Graphics g)
    {
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(AppIcon.Logo, Logo);
        g.Restore(state);
        const string title = "OVR Basics";
        Text(g, title, new(74, 34 - 20, 300, 40), 26, InterfaceStyle.Heading, bold: true, middle: true, minSize: 26);
        // The version right behind the name: same size, colour and gap as in OVR Space Control (16 px, muted, 8 px after the title).
        float left = 74 + TextWidth(g, title, 26, true) + 8;
        Text(g, AppVersion.Text, new((int)left, 34 - 12, 300, 24), 16, InterfaceStyle.Muted, middle: true, minSize: 16);
    }

    private void DrawTabs(Graphics g)
    {
        for (int i = 0; i < TabPages.Length; i++)
        {
            var page = TabPages[i];
            TabPill(g, TabBounds(i), TabLabels[i], TabIcons[i], i == ActiveTab, () => OpenTab(page), answers: page == PanelPage.Settings && Page == PanelPage.Accent);
        }
    }

    /// <summary>A tab was clicked. Settings remembers the page it was opened from; from the Accent color page it goes back to Settings.</summary>
    private void OpenTab(PanelPage page)
    {
        if (page == PanelPage.Settings) OpenSettings();
        else ShowPage(page);
    }

    private string? watchStatus;

    /// <summary>A line from the watch (e.g. while the user moves it in VR): shown in the footer message line while it is not null, before any other message.</summary>
    public string? WatchStatus
    {
        get => watchStatus;
        set
        {
            if (watchStatus == value) return;
            watchStatus = value;
            dirty = true;
        }
    }

    private void DrawFooter(Graphics g)
    {
        bool connected = link.Vr is not null;
        int centerY = FooterTop + FooterHeight / 2;
        ButtonTile(g, FooterBindings, "Controller bindings", BindingsClicked, GlassIcon.Controller, available: connected, radius: 16);
        int pillRight = StatusPill(g, FooterBindings.Right + 16, centerY, connected);
        string? detail = WatchStatus ?? message ?? (store.LastError is { } saveError ? "Could not save the settings: " + saveError : !connected ? link.Status : null);
        if (detail is null) return;
        bool error = WatchStatus is null && (message is not null ? messageIsError : store.LastError is not null);
        int left = pillRight + 14, right = ContentRight;
        Text(g, detail, new(left, FooterTop, right - left, FooterHeight), 18, error ? InterfaceStyle.Warning : InterfaceStyle.Secondary, wrap: true, middle: true, minSize: 18);
    }
}
