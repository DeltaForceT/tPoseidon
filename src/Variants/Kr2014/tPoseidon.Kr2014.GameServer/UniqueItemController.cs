using tPoseidon.Core.Common;
using tPoseidon.Core.InterServer;
using tPoseidon.Core.Net.World;

internal sealed class UniqueItemController
{
    private readonly Func<int, byte?> _objectClassOf;
    private readonly string _logTag;
    private readonly Random _rng = new();
    private readonly object _rngGate = new();

    public UniqueItemController(Func<int, byte?> objectClassOf, string logTag)
    {
        _objectClassOf = objectClassOf ?? throw new ArgumentNullException(nameof(objectClassOf));
        _logTag = logTag ?? throw new ArgumentNullException(nameof(logTag));
    }

    public async Task DutyInfoAsync(InGameSessionState player, ReadOnlyMemory<byte> body)
    {
        ArgumentNullException.ThrowIfNull(player);
        var (_, bossCount, itemCount, expire, now) = UniqueItemMessages.DecodeDutyInfo(body.Span);
        await SendAsync(player, (Opcode)UniqueItemFrames.DutyInfo, UniqueItemFrames.DutyInfoFrame(bossCount, itemCount, expire, now)).ConfigureAwait(false);
        Log(player, $"duty info {bossCount}/{itemCount} sent");
    }

    public async Task WithdrawAllAsync(InGameSessionState player, ReadOnlyMemory<byte> body)
    {
        ArgumentNullException.ThrowIfNull(player);
        var (_, items) = UniqueItemMessages.DecodeWithdrawAll(body.Span);
        var operations = items.Select(gone => new BagOperation(
            QuestResultFrames.Removed, _objectClassOf(gone.ItemIndex) ?? gone.ItemClass, (uint)gone.ItemIndex, BagItemIds.OnWire(gone.ItemUid), 0,
            gone.ItemSlot, gone.RefineType, gone.RefineLevel, gone.RefineState)).ToList();
        foreach (var gone in items) player.TimedItems.Forget(gone.ItemUid);
        await SendAsync(player, Opcode.S2C_UNIQUE_ITEM_WITHDRAWN, UniqueItemFrames.Withdrawn(operations)).ConfigureAwait(false);
        await SendAsync(player, (Opcode)UniqueItemFrames.WithdrawnAll, Array.Empty<byte>()).ConfigureAwait(false);
        Log(player, $"duty failed: {items.Count} absolute unique items withdrawn");
    }

    private void Log(InGameSessionState player, string message) =>
        Console.WriteLine($"{_logTag} [unique] 0x{player.PlayerEntityId:X4} {message}");

    private Task SendAsync(InGameSessionState player, Opcode opcode, byte[] payload)
    {
        byte randKey;
        lock (_rngGate) randKey = (byte)_rng.Next(1, 256);
        return player.SendFrameAsync(opcode, payload, randKey, default);
    }
}
