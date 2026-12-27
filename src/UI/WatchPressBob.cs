// Watch press bob: a damped spring (design 6.1) that squeezes only the pressed button; the renderer draws it scaled about its centre.
namespace OvrBasics;

/// <summary>
/// A press kicks a damped spring. Position 1 = fully pressed in, 0 = at rest, below 0 = the pop forward.
/// <see cref="Step"/> returns the scale factor to give <see cref="WatchRenderState.PressScale"/>.
/// </summary>
internal sealed class WatchPressBob
{
    /// <summary>How much narrower the button gets at Position 1 (fraction of its size).</summary>
    public const float Squeeze = .08f;
    public const float Frequency = 4.5f, Damping = .38f, RestAmplitude = .004f;
    private static readonly float Omega = 2 * MathF.PI * Frequency;
    private static readonly float Sigma = Damping * Omega;
    private static readonly float OmegaD = Omega * MathF.Sqrt(1 - Damping * Damping);
    /// <summary>The start speed that makes a press from rest peak at exactly Position 1.</summary>
    internal static readonly float Kick = Omega * MathF.Exp(Damping * MathF.Acos(Damping) / MathF.Sqrt(1 - Damping * Damping));

    public float Position { get; private set; }
    public float Velocity { get; private set; }
    /// <summary>The slot that moves, -1 at rest.</summary>
    public int Slot { get; private set; } = -1;
    public bool IsActive => Position != 0 || Velocity != 0;
    /// <summary>The current scale of the pressed button (1 at rest).</summary>
    public float Scale => 1 - Squeeze * Position;

    /// <summary>A press on this slot. Another slot snaps the old one back first; fast repeats never push much further than one press.</summary>
    public void Start(int slot)
    {
        if (slot != Slot) Reset();
        Slot = slot;
        Velocity = Math.Max(Velocity, Kick * (1 - Math.Clamp(Position, 0, 1)));
    }

    /// <summary>Moves the spring on by this many seconds (exact step, so the frame rate does not matter). Returns the current scale.</summary>
    public float Step(float seconds)
    {
        if (IsActive && seconds > 0)
        {
            float x0 = Position, v0 = Velocity;
            float e = MathF.Exp(-Sigma * seconds), c = MathF.Cos(OmegaD * seconds), s = MathF.Sin(OmegaD * seconds);
            float x1 = e * (x0 * c + (v0 + Sigma * x0) / OmegaD * s);
            float v1 = e * (v0 * c - (Sigma * v0 + Omega * Omega * x0) / OmegaD * s);
            // Snap to rest so the picture returns to exactly its base look.
            if (!float.IsFinite(x1) || !float.IsFinite(v1) || x1 * x1 + v1 / Omega * (v1 / Omega) < RestAmplitude * RestAmplitude) Reset();
            else (Position, Velocity) = (x1, v1);
        }
        return Scale;
    }

    public void Reset() => (Position, Velocity, Slot) = (0, 0, -1);
}
