using tPoseidon.Core.Common;
using tPoseidon.Core.Game.Stats;
using tPoseidon.Core.Net.Dialogs;
using tPoseidon.Core.Net.Social;
using tPoseidon.Core.Net.World;

internal sealed class GuildGelderController : IDisposable
{
    private readonly SystemServerLink _link;
    private readonly Func<ulong, InGameSessionState?> _playerById;
    private readonly string _logTag;
    private readonly Random _rng = new();

    public GuildGelderController(SystemServerLink link, Func<ulong, InGameSessionState?> playerById, string logTag)
    {
        _link = link ?? throw new ArgumentNullException(nameof(link));
        _playerById = playerById ?? throw new ArgumentNullException(nameof(playerById));
        _logTag = logTag ?? throw new ArgumentNullException(nameof(logTag));
        _link.OrderReceived += OrderAsync;
    }

    public void Dispose() => _link.OrderReceived -= OrderAsync;

    private Task OrderAsync(OfficerOrder order, CancellationToken ct) => order.OrderType switch
    {
        GuildMaintainFrames.OrderAskGelder => AskAsync(order, ct),
        GuildMaintainFrames.OrderSetGelder => SetAsync(order),
        _ => Task.CompletedTask,
    };

    private async Task AskAsync(OfficerOrder order, CancellationToken ct)
    {
        if (_playerById(order.CharacterId)?.Stats is not { } stats)
        {
            Console.WriteLine($"{_logTag} [guild] gelder asked for 0x{order.CharacterId:X}: not in this game server");
            return;
        }
        var gelder = (uint)Math.Min(stats.Money, uint.MaxValue);
        await _link.ReportAsync(order with { OrderType = GuildMaintainFrames.ReportGelder, Data = GuildMaintainFrames.GelderOrder(gelder) }, ct).ConfigureAwait(false);
    }

    private async Task SetAsync(OfficerOrder order)
    {
        if (GuildMaintainFrames.ReadGelder(order.Data) is not { } gelder || _playerById(order.CharacterId) is not { Stats: { } stats } player) return;
        stats.GrantMoney(gelder - stats.Money, StatChangeSource.Guild);
        byte randKey;
        lock (_rng) randKey = (byte)_rng.Next(1, 256);
        await player.SendFrameAsync(Opcode.S2C_MONEY, GroundItemFrames.Money(stats.Money), randKey, default).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} [guild] 0x{order.CharacterId:X} gelder set to {stats.Money}");
    }
}
