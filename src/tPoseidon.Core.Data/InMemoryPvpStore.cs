namespace tPoseidon.Core.Data;

public sealed class InMemoryPvpStore : IPvpStore
{
    public const int InitialLadder = 1000;

    private readonly object _gate = new();
    private readonly Dictionary<ulong, PvpLadder> _ladders = new();
    private readonly List<PvpMatch> _matches = new();
    private long _nextSeq = 1;

    public PvpLadder SelectLadder(ulong characterId)
    {
        lock (_gate)
        {
            if (_ladders.TryGetValue(characterId, out var held)) return held;
            var created = new PvpLadder { CharacterId = characterId, Ladder = InitialLadder };
            _ladders[characterId] = created;
            return created;
        }
    }

    public int InsertMatch(PvpMatchInsert match)
    {
        ArgumentNullException.ThrowIfNull(match);
        lock (_gate)
        {
            var staged = new Dictionary<ulong, PvpLadder>();
            var rows = new List<PvpMatch>();
            if (match.Maker.Result > 0)
            {
                if (!TryApply(staged, match.Maker)) return PvpMatchInsertError.MakerLadderMissing;
                rows.Add(Row(match, match.Maker, match.Challenger, 0));
            }
            if (match.Challenger.Result > 0)
            {
                if (!TryApply(staged, match.Challenger)) return PvpMatchInsertError.ChallengerLadderMissing;
                rows.Add(Row(match, match.Challenger, match.Maker, 1));
            }
            foreach (var (id, ladder) in staged) _ladders[id] = ladder;
            foreach (var row in rows) _matches.Add(row with { MatchSeq = _nextSeq++ });
            return PvpMatchInsertError.None;
        }
    }

    public IReadOnlyList<PvpMatch> GetMatchesForCharacter(ulong characterId, int limit = 50)
    {
        lock (_gate)
        {
            return _matches.Where(match => match.CharacterId == characterId).OrderByDescending(match => match.MatchEnd).Take(limit).ToList();
        }
    }

    private bool TryApply(Dictionary<ulong, PvpLadder> staged, PvpMatchSide side)
    {
        if (!staged.TryGetValue(side.CharacterId, out var ladder) && !_ladders.TryGetValue(side.CharacterId, out ladder)) return false;
        staged[side.CharacterId] = ladder with
        {
            Ladder = ladder.Ladder + side.GetLadder,
            MatchCount = Bump(ladder.MatchCount, side.Result is >= 1 and <= 4 ? 1 : 0),
            WinCount = Bump(ladder.WinCount, side.Result == 1 ? 1 : 0),
            LoseCount = Bump(ladder.LoseCount, side.Result == 2 ? 1 : 0),
            DrawCount = Bump(ladder.DrawCount, side.Result == 3 ? 1 : 0),
            DiscCount = Bump(ladder.DiscCount, side.Result == 4 ? 1 : 0),
        };
        return true;
    }

    private static PvpMatch Row(PvpMatchInsert match, PvpMatchSide side, PvpMatchSide other, byte joinType) => new()
    {
        MatchBegin = match.MatchBegin,
        MatchEnd = match.MatchEnd,
        MatchType = match.MatchType,
        MatchMap = match.MatchMap,
        MatchTimeout = match.MatchTimeout,
        JoinType = joinType,
        CharacterId = side.CharacterId,
        OpponentCharacterId = other.CharacterId,
        GetLadder = side.GetLadder,
        GetExp = side.GetExp,
        MatchResult = side.Result,
    };

    private static short Bump(short value, int by) => (short)Math.Min(value + by, short.MaxValue);
}
