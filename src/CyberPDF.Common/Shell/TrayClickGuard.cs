namespace CyberPDF.Common.Shell;

/// <summary>
/// Time-based guard for repeated tray clicks. The shell can deliver a down,
/// an up and a synthetic repeat for one physical click; without a guard those
/// open two menus or toggle the window twice.
/// </summary>
public sealed class TrayClickGuard
{
    private const long Never = long.MinValue;
    private readonly long _intervalMs;
    private long _lastTicks = Never;

    public TrayClickGuard(long intervalMs)
    {
        _intervalMs = Math.Max(0, intervalMs);
    }

    /// <summary>Returns true only when enough time has passed since the last accepted event.</summary>
    public bool Allow(long nowTicks)
    {
        var elapsed = unchecked(nowTicks - _lastTicks);
        if (_lastTicks != Never && elapsed >= 0 && elapsed < _intervalMs)
        {
            return false;
        }
        _lastTicks = nowTicks;
        return true;
    }

    /// <summary>Stamps an event without consuming a guard slot. Used when a menu closes.</summary>
    public void Stamp(long nowTicks) => _lastTicks = nowTicks;

    public void Reset() => _lastTicks = Never;
}
