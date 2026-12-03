using System.Collections.Concurrent;

namespace tPoseidon.Core.Net.Social;

public sealed class PartyShareBook
{
    public const float RateEpsilon = 0.005f;
    public const float PercentUnit = 0.01f;
    public const double PostThreshold = 0.99;

    private readonly ConcurrentDictionary<ulong, Bound> _bound = new();

    public PartyShareBook(SystemServerLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        link.OrderReceived += ApplyAsync;
    }

    public event Func<IReadOnlyList<ulong>, Task>? SlotsChanged;

    public (float Exp, float Tm) RateSlots(ulong characterId) =>
        _bound.TryGetValue(characterId, out var held)
            ? ((float)(held.Entry.ExpBonus + (double)RateEpsilon), (float)(held.Entry.TmBonus + (double)RateEpsilon))
            : (0f, 0f);

    public IReadOnlyList<(ulong CharacterId, int Gain)>? SplitExp(ulong earner, int amount) =>
        Split(earner, amount, e => e.ExpPercent, e => e.ExpBonus);

    public IReadOnlyList<(ulong CharacterId, int Gain)>? SplitTm(ulong earner, int amount) =>
        Split(earner, amount, e => e.TmPercent, e => e.TmBonus);

    public async Task<bool> ShareExpAsync(ulong earner, int amount, Func<ulong, int, Task> deliver)
    {
        ArgumentNullException.ThrowIfNull(deliver);
        if (SplitExp(earner, amount) is not { } gains) return false;
        foreach (var (characterId, gain) in gains) await deliver(characterId, gain).ConfigureAwait(false);
        return true;
    }

    public static int GainFor(int amount, float bonus, ushort percent)
    {
        var share = Math.Min(percent * PercentUnit, 1f);
        var boosted = (float)(amount + (int)(amount * (bonus + RateEpsilon)));
        return (int)(boosted * share);
    }

    public bool AreGrouped(ulong first, ulong second) =>
        first != second
        && _bound.TryGetValue(first, out var firstBound)
        && _bound.TryGetValue(second, out var secondBound)
        && firstBound.OrderId == secondBound.OrderId
        && firstBound.Group.Contains(second);

    public bool SharesItems(ulong owner, ulong picker) =>
        AreGrouped(owner, picker) && _bound.TryGetValue(owner, out var ownerBound) && ownerBound.ItemShare != 0;

    public async Task ApplyAsync(OfficerOrder order, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(order);
        switch (order.OrderType)
        {
            case SystemLinkFrames.OrderShareExp:
                var share = PartyBonusTables.DecodeShare(order.Data);
                var group = share.Entries.Select(e => e.CharacterId).ToArray();
                foreach (var entry in share.Entries) _bound[entry.CharacterId] = new Bound(order.OrderId, share.ShareFlag, share.ItemShare, entry, group);
                await RaiseAsync(group).ConfigureAwait(false);
                break;
            case SystemLinkFrames.OrderCancel:
                var cancelled = SystemLinkFrames.ReadCancelledOrderId(order.Data);
                var released = new List<ulong>();
                foreach (var (characterId, bound) in _bound)
                {
                    if (bound.OrderId == cancelled && _bound.TryRemove(new KeyValuePair<ulong, Bound>(characterId, bound))) released.Add(characterId);
                }
                if (released.Count > 0) await RaiseAsync(released).ConfigureAwait(false);
                break;
        }
    }

    private Task RaiseAsync(IReadOnlyList<ulong> characters) => SlotsChanged is { } changed ? changed(characters) : Task.CompletedTask;

    private List<(ulong CharacterId, int Gain)>? Split(ulong earner, int amount, Func<PartyShareEntry, ushort> percentOf, Func<PartyShareEntry, float> bonusOf)
    {
        if (!_bound.TryGetValue(earner, out var bound)) return null;
        var recipients = bound.ShareFlag == 0 ? new[] { earner } : bound.Group;
        var gains = new List<(ulong CharacterId, int Gain)>(recipients.Count);
        foreach (var recipient in recipients)
        {
            if (!_bound.TryGetValue(recipient, out var theirs) || theirs.OrderId != bound.OrderId) continue;
            var percent = percentOf(theirs.Entry);
            if ((int)(amount * Math.Min(percent * PercentUnit, 1f) + PostThreshold) == 0) continue;
            gains.Add((recipient, GainFor(amount, bonusOf(theirs.Entry), percent)));
        }
        return gains;
    }

    private sealed record Bound(ushort OrderId, byte ShareFlag, byte ItemShare, PartyShareEntry Entry, IReadOnlyList<ulong> Group);
}
