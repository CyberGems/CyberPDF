namespace CyberPDF.Common.Layout;

/// <summary>
/// Exponential smooth-scroll integrator shared by the document viewer and
/// custom scrollable panels. Frame 0 takes a crisp first step so wheel input
/// responds immediately while subsequent ticks converge smoothly to the target.
/// </summary>
public sealed class SmoothScrollPhysics
{
    private const double FirstStepFactor = 0.24;

    private readonly double _snapThreshold;

    public SmoothScrollPhysics(double timeConstantMs = 55.0, double snapThreshold = 0.65)
    {
        TimeConstantMs = Math.Max(1.0, timeConstantMs);
        _snapThreshold = Math.Max(0.05, snapThreshold);
    }

    public double Current { get; private set; }

    public double Target { get; private set; }

    public bool IsActive { get; private set; }

    public double TimeConstantMs { get; }

    public static double WheelDeltaToPixels(int wheelDelta, double pixelsPerNotch)
        => -(wheelDelta / 120.0) * pixelsPerNotch;

    public int AddImpulse(double deltaPx, int currentPosition, int min, int max, bool immediate = false)
    {
        var lo = Math.Min(min, max);
        var hi = Math.Max(min, max);
        var clampedCurrent = Math.Clamp(currentPosition, lo, hi);

        if (!IsActive)
        {
            Current = clampedCurrent;
            Target = clampedCurrent;
        }

        Target = Math.Clamp(Target + deltaPx, lo, hi);

        if (immediate)
        {
            Current = Target;
            IsActive = false;
            return (int)Math.Round(Current);
        }

        var remaining = Target - Current;
        if (Math.Abs(remaining) < _snapThreshold)
        {
            Current = Target;
            IsActive = false;
            return (int)Math.Round(Current);
        }

        var step = remaining * FirstStepFactor;
        if (Math.Abs(remaining) >= 1.0 && Math.Abs(step) < 1.0)
        {
            step = Math.Sign(remaining);
        }

        Current = Math.Clamp(Current + step, lo, hi);
        if (Math.Abs(Target - Current) < _snapThreshold)
        {
            Current = Target;
            IsActive = false;
        }
        else
        {
            IsActive = true;
        }

        return (int)Math.Round(Current);
    }

    public int Step(double elapsedMs, int min, int max)
    {
        var lo = Math.Min(min, max);
        var hi = Math.Max(min, max);
        Target = Math.Clamp(Target, lo, hi);

        var dt = Math.Clamp(elapsedMs, 1.0, 64.0);
        var alpha = 1.0 - Math.Exp(-dt / TimeConstantMs);
        Current = Math.Clamp(Current + (Target - Current) * alpha, lo, hi);

        if (Math.Abs(Target - Current) < _snapThreshold)
        {
            Current = Target;
            IsActive = false;
        }

        return (int)Math.Round(Current);
    }

    public void Sync(int position)
    {
        Current = position;
        Target = position;
        IsActive = false;
    }
}
