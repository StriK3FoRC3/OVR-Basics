// ConfigPanel live watch preview: the real watch (WatchLayout + WatchRender) drawn from the current settings, scaled to fit a card. Redrawn only when a setting, the accent or the clock/battery data changed.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    private Bitmap? previewBitmap;
    private bool previewDirty = true;
    private string previewKey = "";
    /// <summary>The clock of the sample data (a self test or a preview picture fixes it).</summary>
    internal Func<DateTime> Now { get; set; } = () => DateTime.Now;

    /// <summary>Sample data while the host gives none: HMD 87 %, left 54 %, right 18 %, one tracker 72 %.</summary>
    private WatchInfoState SampleInfo() => new(Now(),
    [
        new BatteryChip(BatteryDeviceKind.Headset, "HMD", 87, false),
        new BatteryChip(BatteryDeviceKind.LeftController, "L", 54, false),
        new BatteryChip(BatteryDeviceKind.RightController, "R", 18, false),
        new BatteryChip(BatteryDeviceKind.Tracker, "T1", 72, false)
    ]);

    private WatchInfoState CurrentInfo() => LiveInfo?.Invoke() ?? SampleInfo();

    /// <summary>The layout of the watch as it is now (current settings, live or sample data): what the preview and the Layout editor show.</summary>
    internal WatchLayout CurrentLayout() => WatchLayout.Create(S, CurrentInfo());

    private static string InfoKey(WatchInfoState info) =>
        info.Now.ToString("yyyyMMddHHmmss") + "|" + string.Join(",", info.Batteries.Select(c => $"{c.Kind}{c.ShortLabel}{c.Percent}{c.Charging}"));

    /// <summary>Called every tick: when the time (to the second) or a battery value changed, the preview is stale.</summary>
    private void CheckPreviewInfo()
    {
        if (Page != PanelPage.Accent && Page != PanelPage.Layout) return;
        string key = InfoKey(CurrentInfo());
        if (key == previewKey) return;
        previewKey = key;
        previewDirty = true;
        dirty = true;
    }

    private WatchLayout? previewLayout;
    private string? previewDimmedId;

    /// <summary>
    /// The real watch (the same render path as in VR, at <see cref="WatchLayout.UploadSize"/>) from the current settings and data, cached until a setting or the data changed or the dimmed button changed.
    /// <paramref name="dimmedId"/>: a button drawn "taken out" (the Layout editor's dragged button). <paramref name="layout"/> is the layout it was rendered from.
    /// </summary>
    private Bitmap RenderedWatch(out WatchLayout layout, string? dimmedId = null)
    {
        var info = CurrentInfo();
        previewKey = InfoKey(info);
        if (previewDirty || previewBitmap is null || previewLayout is null || previewDimmedId != dimmedId)
        {
            previewDirty = false;
            previewDimmedId = dimmedId;
            previewLayout = WatchLayout.Create(S, info);
            if (previewBitmap is null || previewBitmap.Size != previewLayout.UploadSize)
            {
                previewBitmap?.Dispose();
                previewBitmap = new Bitmap(previewLayout.UploadSize.Width, previewLayout.UploadSize.Height, PixelFormat.Format32bppArgb);
            }
            int dimmed = dimmedId is null ? -1 : previewLayout.Slots.ToList().FindIndex(slot => slot.ButtonId == dimmedId);
            WatchRender.Render(previewBitmap, previewLayout, S, info, new WatchRenderState { DimmedSlot = dimmed });
        }
        layout = previewLayout;
        return previewBitmap;
    }

    /// <summary>Draws a rendered watch scaled into <paramref name="target"/> (bicubic).</summary>
    private static void DrawWatchBitmap(Graphics g, Bitmap watch, RectangleF target)
    {
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(watch, target);
        g.Restore(state);
    }

    /// <summary>A card "Preview" with the live watch inside, centred and scaled to fit (never enlarged past its own size).</summary>
    private void PreviewCard(Graphics g, Rectangle card)
    {
        Card(g, card, "Preview", GlassIcon.Wrist);
        var area = new Rectangle(card.X + 14, card.Y + CardHeader, card.Width - 28, card.Height - CardHeader - CardBottomPad);
        var watch = RenderedWatch(out var layout);
        if (layout.IsEmpty)
        {
            Text(g, "Nothing on the watch.", area, 18, InterfaceStyle.Muted, minSize: 15, centered: true, middle: true);
            return;
        }
        float scale = Math.Min(1f, Math.Min(area.Width / (float)watch.Width, area.Height / (float)watch.Height));
        float w = watch.Width * scale, h = watch.Height * scale;
        DrawWatchBitmap(g, watch, new RectangleF(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
    }

    // ---- Changing a setting ----

    /// <summary>Every settings change goes through here: the change runs, the store is marked dirty, <see cref="SettingsChanged"/> is raised and the panel (and its preview) redraws.</summary>
    private void Apply(Action change)
    {
        change();
        store.MarkDirty();
        previewDirty = true;
        dirty = true;
        SettingsChanged?.Invoke();
    }
}
