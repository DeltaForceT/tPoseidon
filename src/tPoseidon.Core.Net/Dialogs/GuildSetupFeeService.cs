using tPoseidon.Core.Common;
using tPoseidon.Core.Game.Quests;
using tPoseidon.Core.Net.World;

namespace tPoseidon.Core.Net.Dialogs;

public sealed class GuildSetupFeeService
{
    private readonly Func<GuildSetupRequirement?> _requirement;
    private readonly Func<int> _level;
    private readonly Func<long> _money;
    private readonly Action<long> _spend;
    private readonly Func<ushort, byte[], CancellationToken, Task> _send;

    public GuildSetupFeeService(
        Func<GuildSetupRequirement?> requirement,
        Func<int> level,
        Func<long> money,
        Action<long> spend,
        Func<ushort, byte[], CancellationToken, Task> send)
    {
        _requirement = requirement ?? throw new ArgumentNullException(nameof(requirement));
        _level = level ?? throw new ArgumentNullException(nameof(level));
        _money = money ?? throw new ArgumentNullException(nameof(money));
        _spend = spend ?? throw new ArgumentNullException(nameof(spend));
        _send = send ?? throw new ArgumentNullException(nameof(send));
    }

    public async Task<bool> ChargeAsync(CancellationToken ct)
    {
        if (_requirement() is not { } requirement || !GuildSetupRules.CanCharge(requirement, _level(), _money())) return false;
        _spend(-requirement.MinGelder);
        await _send((ushort)Opcode.S2C_MONEY, GroundItemFrames.Money(_money()), ct).ConfigureAwait(false);
        await _send(NpcFunctionFrames.GuildFeeCharged, NpcFunctionFrames.GuildFeeChargedFrame(requirement.MinGelder), ct).ConfigureAwait(false);
        return true;
    }
}
