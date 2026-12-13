namespace tPoseidon.Core.Net.Trident;

public sealed class SessionParamHeartbeat
{
    public static readonly TimeSpan Window = TimeSpan.FromMilliseconds(180000);
    public static readonly TimeSpan SweepPeriod = TimeSpan.FromSeconds(1);

    private readonly TimeProvider _time;
    private readonly object _lock = new();
    private bool _armed = true;
    private long _stamp;

    public SessionParamHeartbeat(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        _stamp = _time.GetTimestamp();
    }

    public void Stamp()
    {
        lock (_lock)
        {
            _armed = true;
            _stamp = _time.GetTimestamp();
        }
    }

    public bool Check()
    {
        lock (_lock)
        {
            if (!_armed)
            {
                return true;
            }

            _armed = _time.GetElapsedTime(_stamp) < Window;
            return _armed;
        }
    }
}
