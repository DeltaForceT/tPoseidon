namespace tPoseidon.Core.LibConfig;

public sealed record MonsterSpeechLine(string Text, int Cumulative);

public sealed class MonsterSpeechTable
{
    public const string TablePrefix = "MonSpeech_";
    public const int LineSlots = 3;
    public const int Scale = 1000;
    public const int CriticalHitKind = 0;
    public const int BattleEntryKind = 1;
    public const int AttackerLimitKind = 3;

    private readonly IReadOnlyDictionary<int, IReadOnlyList<MonsterSpeechLine>> _byKind;

    public MonsterSpeechTable(IReadOnlyDictionary<int, IReadOnlyList<MonsterSpeechLine>> byKind)
    {
        ArgumentNullException.ThrowIfNull(byKind);
        _byKind = byKind;
    }

    public IReadOnlyDictionary<int, IReadOnlyList<MonsterSpeechLine>> Kinds => _byKind;

    public static MonsterSpeechTable Empty { get; } = new(new Dictionary<int, IReadOnlyList<MonsterSpeechLine>>());

    public IReadOnlyList<MonsterSpeechLine> Lines(int kind) =>
        _byKind.TryGetValue(kind, out var lines) ? lines : Array.Empty<MonsterSpeechLine>();

    public static int CumulativeOf(float ratio, int previous) => (int)((double)ratio * Scale) + previous;

    public string? Pick(int kind, Func<int, int> draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        var lines = Lines(kind);
        if (lines.Count == 0) return null;
        if (lines.Count == 1) return lines[0].Text;
        var roll = draw(Scale);
        foreach (var line in lines)
        {
            if (roll < line.Cumulative) return line.Text;
        }
        return null;
    }
}
