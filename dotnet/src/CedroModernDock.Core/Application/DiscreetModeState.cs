namespace CedroModernDock.Core.Application;

/// <summary>Tracks uninterrupted idle time and intentional pointer hover.</summary>
public sealed class DiscreetModeState
{
    private static readonly TimeSpan WakeDwell = TimeSpan.FromMilliseconds(150);
    private TimeSpan? _idleSince;
    private TimeSpan? _hoverSince;
    private bool _isIdle;

    public bool Update(bool enabled, bool interacting, int delayMilliseconds, TimeSpan now, bool pointerOverDock = false)
    {
        if (!enabled || interacting)
        {
            Reset();
            return false;
        }
        if (pointerOverDock)
        {
            _idleSince = null;
            _hoverSince ??= now;
            if (_isIdle && now - _hoverSince < WakeDwell) return true;
            Reset();
            return false;
        }
        _hoverSince = null;
        _idleSince ??= now;
        _isIdle |= now - _idleSince.Value >= TimeSpan.FromMilliseconds(Math.Clamp(delayMilliseconds, 0, 1000));
        return _isIdle;
    }

    public void Reset()
    {
        _idleSince = null;
        _hoverSince = null;
        _isIdle = false;
    }
}
