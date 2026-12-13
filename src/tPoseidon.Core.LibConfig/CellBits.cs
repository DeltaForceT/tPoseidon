namespace tPoseidon.Core.LibConfig;

public sealed class CellBits
{
    private const int WordShift = 6;
    private const int WordMask = 63;

    private readonly ulong[] _words;

    public CellBits(int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        Length = length;
        _words = new ulong[(length + WordMask) >> WordShift];
    }

    public int Length { get; }

    public bool this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Length) throw new ArgumentOutOfRangeException(nameof(index));
            return (_words[index >> WordShift] & (1UL << (index & WordMask))) != 0;
        }
        set
        {
            if ((uint)index >= (uint)Length) throw new ArgumentOutOfRangeException(nameof(index));
            var bit = 1UL << (index & WordMask);
            if (value) _words[index >> WordShift] |= bit;
            else _words[index >> WordShift] &= ~bit;
        }
    }
}
