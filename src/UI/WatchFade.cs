// Watch opacity maths (design 7.2): transparency, pointed-at blend and hide-at-angle fade. Pure, no OpenVR.
namespace OvrBasics;

internal static class WatchFade
{
    /// <summary>Transparency in percent (0 = solid); the watch never goes fully invisible.</summary>
    public const int MaxTransparency = 90;
    /// <summary>Hide-at-angle fades across this many degrees, centred on the chosen angle.</summary>
    public const float HideFadeRange = 20;
    /// <summary>How fast the angle fade follows (full fade per second), so tracking jitter can not make it shimmer.</summary>
    public const float FadePerSecond = 5;
    /// <summary>Below this fade the watch is too faint to click.</summary>
    public const float ClickableFade = .5f;
    /// <summary>Time the opacity takes to change between the normal and the pointed-at value.</summary>
    public const int PointedFadeMs = 250;

    /// <summary>Target visibility for hide-at-angle: 1 when facing the eyes, fading linearly to 0 across <see cref="HideFadeRange"/> degrees centred on the angle. Always 1 when the option is off (0).</summary>
    public static float AngleFade(int hideAngle, float viewAngle) => hideAngle <= 0 ? 1
        : Math.Clamp((hideAngle + HideFadeRange / 2 - viewAngle) / HideFadeRange, 0, 1);

    /// <summary>With the SteamVR dashboard open the watch is never fainter than this (it is there to be grabbed).</summary>
    public const float DashboardMinOpacity = .5f;

    /// <summary>
    /// The fade the watch steps toward: 1 while held, while the dashboard is open (the watch must be there to grab, whatever the view angle) and while the head is not tracked;
    /// else the hide-at-angle fade.
    /// </summary>
    public static float Target(int hideAngle, float viewAngle, bool grabbing, bool dashboard, bool headTracked) =>
        grabbing || dashboard || !headTracked ? 1 : AngleFade(hideAngle, viewAngle);

    /// <summary>Moves the current fade toward its target at <see cref="FadePerSecond"/>.</summary>
    public static float StepFade(float current, float target, float seconds)
    {
        float step = FadePerSecond * Math.Max(0, seconds);
        return current < target ? Math.Min(target, current + step) : Math.Max(target, current - step);
    }

    /// <summary>Transparency while pointed at, kept between 0 and the Transparency setting (never more transparent than normal).</summary>
    public static int LimitPointed(int pointedTransparency, int transparency) =>
        Math.Clamp(pointedTransparency, 0, Math.Clamp(transparency, 0, MaxTransparency));

    /// <summary>Moves the 0..1 pointed-at blend toward 1 (pointed) or 0 over <see cref="PointedFadeMs"/>, landing exactly on the end.</summary>
    public static float StepPointedBlend(float current, bool pointed, float seconds)
    {
        float step = Math.Max(0, seconds) * 1000f / PointedFadeMs;
        return pointed ? Math.Min(1f, current + step) : Math.Max(0f, current - step);
    }

    /// <summary>Opacity before the hide-at-angle fade: the normal opacity mixed with the pointed-at one by the blend (0..1).</summary>
    public static float BaseOpacity(int transparency, int pointedTransparency, float blend)
    {
        float normal = 1 - transparency / 100f, pointedValue = 1 - pointedTransparency / 100f;
        return normal + (pointedValue - normal) * Math.Clamp(blend, 0f, 1f);
    }

    /// <summary>The final overlay opacity: <c>round(baseOpacity * fade * 100) / 100</c>. At or below 0.001 fade the watch is hidden.</summary>
    public static float Opacity(float baseOpacity, float fade) => MathF.Round(baseOpacity * fade * 100) / 100;
}
