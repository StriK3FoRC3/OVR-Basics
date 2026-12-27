// WatchHost, picture side: draws the watch texture (WatchRender) and uploads it once to all strips; the preview for the config panel.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace OvrBasics;

internal sealed partial class WatchHost
{
    private Bitmap? bitmap;
    private byte[] pixels = [];

    /// <summary>The picture signature of a render state (self tests read it too).</summary>
    internal static RenderSig SignatureOf(WatchRenderState state)
    {
        var pointer = state.Pointer;
        return new RenderSig(state.HoverSlot, state.PressedSlot, (int)MathF.Round(state.PressScale * 1000),
            pointer is PointF p ? (int)MathF.Round(p.X) : 0, pointer is PointF q ? (int)MathF.Round(q.Y) : 0, pointer is not null, state.Grabbed, state.GrabHint, state.FailedSlot);
    }

    /// <summary>
    /// Draws and uploads when something visible changed. Layout, info, hover, grab, press and red ring changes go out at once; pointer-dot moves and press-bob frames
    /// at most every <see cref="SoftUploadMs"/> (a skipped one stays pending: its picture differs from the last upload, so it goes out on a later tick).
    /// </summary>
    private void UploadIfDue(OpenVr v, AppSettings settings, WatchLayout currentLayout, long now)
    {
        var sig = SignatureOf(state);
        bool urgent = textureDirty || contentDirty || sig.Hover != lastSig.Hover || sig.Pressed != lastSig.Pressed || sig.Grabbed != lastSig.Grabbed || sig.GrabHint != lastSig.GrabHint || sig.Failed != lastSig.Failed
            || sig.HasPointer != lastSig.HasPointer && !sig.HasPointer; // the dot leaving goes out at once
        bool soft = sig != lastSig;
        if (!urgent && !(soft && now - lastUploadMs >= SoftUploadMs)) return;

        Draw(currentLayout, settings, info, state);
        v.UploadOverlayGroup(handles, pixels, bitmap!.Width, bitmap.Height);
        lastSig = sig;
        lastUploadMs = now;
        textureDirty = contentDirty = false;
        hasTexture = true;
    }

    /// <summary>Renders into <see cref="bitmap"/> (made at the layout's upload size) and copies its BGRA pixels into <see cref="pixels"/>.</summary>
    private void Draw(WatchLayout currentLayout, AppSettings settings, WatchInfoState shownInfo, WatchRenderState renderState)
    {
        var size = currentLayout.UploadSize;
        if (bitmap is null || bitmap.Size != size)
        {
            bitmap?.Dispose();
            bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        }
        InterfaceStyle.SetAccent(settings.AccentColor1, settings.AccentColor2);
        WatchRender.Render(bitmap, currentLayout, settings, shownInfo, renderState);
        int length = size.Width * size.Height * 4;
        if (pixels.Length < length) pixels = new byte[length];
        var data = bitmap.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            if (data.Stride == size.Width * 4) Marshal.Copy(data.Scan0, pixels, 0, length);
            else for (int y = 0; y < size.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * size.Width * 4, size.Width * 4);
        }
        finally { bitmap.UnlockBits(data); }
    }

    /// <summary>
    /// The current watch picture for the config panel, scaled down to fit <paramref name="max"/> (never up), without pointer dot, hover or grab outline. A new bitmap each call (the caller disposes it);
    /// call it when something changed, not every frame. Works without SteamVR (battery chips are those read last, none before the first read). Null when <paramref name="max"/> is empty or drawing failed.
    /// </summary>
    public Bitmap? RenderPreview(Size max)
    {
        if (max.Width <= 0 || max.Height <= 0) return null;
        try
        {
            var settings = store.Current;
            var previewInfo = new WatchInfoState(DateTime.Now, settings.ShowBattery ? info.Batteries : []);
            var previewLayout = WatchLayout.Create(settings, previewInfo);
            var size = previewLayout.UploadSize;
            var full = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
            InterfaceStyle.SetAccent(settings.AccentColor1, settings.AccentColor2);
            WatchRender.Render(full, previewLayout, settings, previewInfo, new WatchRenderState());
            float scale = Math.Min(1f, Math.Min(max.Width / (float)size.Width, max.Height / (float)size.Height));
            if (scale >= 1f) return full;
            var scaled = new Bitmap(Math.Max(1, (int)MathF.Round(size.Width * scale)), Math.Max(1, (int)MathF.Round(size.Height * scale)), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(scaled))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(full, new Rectangle(Point.Empty, scaled.Size));
            }
            full.Dispose();
            return scaled;
        }
        catch (Exception) { return null; }
    }
}
