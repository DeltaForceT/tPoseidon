internal sealed class DrillStatistics
{
    private readonly object _gate = new();
    private long _depthSum;
    private long _finds;

    public void AddDepth(int depth)
    {
        lock (_gate) _depthSum += Math.Max(0, depth);
    }

    public void AddFind()
    {
        lock (_gate) _finds++;
    }

    public (uint DepthSum, uint Finds)? Take()
    {
        lock (_gate)
        {
            if (_depthSum == 0 && _finds == 0) return null;
            var taken = ((uint)Math.Min(_depthSum, uint.MaxValue), (uint)Math.Min(_finds, uint.MaxValue));
            _depthSum = 0;
            _finds = 0;
            return taken;
        }
    }
}
