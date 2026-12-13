using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;
using tPoseidon.Core.Net.World;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class PvpHandler : IInterServerHandler
{
    public static readonly InterServerOpcode[] Requests =
    {
        InterServerOpcode.PvpcmdLadderLoad,
        InterServerOpcode.PvpcmdMatchUpdate,
        InterServerOpcode.PvpcmdRewardItem,
    };

    private readonly IPvpStore _pvp;
    private readonly IItemStore _items;
    private readonly ICharStore _characters;

    public PvpHandler(IPvpStore pvp, IItemStore items, ICharStore characters)
    {
        _pvp = pvp ?? throw new ArgumentNullException(nameof(pvp));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _characters = characters ?? throw new ArgumentNullException(nameof(characters));
    }

    public async ValueTask HandleAsync(MasterServerSession session, InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(ctx);
        var (opcode, body) = frame.Opcode switch
        {
            InterServerOpcode.PvpcmdLadderLoad => LoadLadder(frame, ctx),
            InterServerOpcode.PvpcmdMatchUpdate => UpdateMatch(frame, ctx),
            _ => RewardItem(frame, ctx),
        };
        await session.SendAsync(new InterServerFrame
        {
            Opcode = opcode,
            Header = new InterServerHeader
            {
                SourceServerIndex = 0,
                DestServerIndex = frame.Header.SourceServerIndex,
                CharUid = frame.Header.CharUid,
                RequestId = frame.Header.RequestId,
            },
            Body = body,
        }, ct).ConfigureAwait(false);
    }

    private (InterServerOpcode Opcode, byte[] Body) LoadLadder(InterServerFrame frame, MasterContext ctx)
    {
        var (zone, characterId) = PvpMessages.DecodeLadderRequest(frame.Body);
        try
        {
            var ladder = _pvp.SelectLadder(characterId);
            var record = new tPoseidon.Core.Game.PvP.PvpRecord(ladder.Ladder, ladder.MatchCount, ladder.WinCount, ladder.LoseCount, ladder.DiscCount);
            ctx.Log($"Load PvPBattleRecord (O):owner:{characterId}");
            return (InterServerOpcode.PvpcmdLadderLoadAckOk, PvpMessages.EncodeLadderAck(zone, characterId, record));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log($"Load PvPBattleRecord (X):owner:{characterId}: store threw {ex.GetType().Name}: {ex.Message}");
            return (InterServerOpcode.PvpcmdLadderLoadAckCancel, PvpMessages.EncodeLadderAck(zone, characterId, null));
        }
    }

    private (InterServerOpcode Opcode, byte[] Body) UpdateMatch(InterServerFrame frame, MasterContext ctx)
    {
        var (match, host, guest) = PvpMessages.DecodeMatchUpdate(frame.Body);
        var zone = (ushort)host.Zone;
        try
        {
            var error = _pvp.InsertMatch(new PvpMatchInsert(
                match.Begin.ToMinutePrecisionLocal(),
                match.End.ToMinutePrecisionLocal(),
                (byte)match.MatchType,
                (short)host.Zone,
                (byte)match.Timeout,
                new PvpMatchSide(host.CharacterId, host.LadderGain, (int)host.Exp, (byte)host.Result),
                new PvpMatchSide(guest.CharacterId, guest.LadderGain, (int)guest.Exp, (byte)guest.Result)));
            if (error != PvpMatchInsertError.None) ctx.Log($"usps_pvp_match_insert answered error {error} for host {host.CharacterId} guest {guest.CharacterId}; the rows were rolled back");
            ctx.Log($"Update PvPBattleRecord (O):Host:{host.CharacterId}-Guest:{guest.CharacterId}");
            return (InterServerOpcode.PvpcmdMatchUpdateAckOk, PvpMessages.EncodeMatchUpdateAck(zone));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log($"Update PvPBattleRecord (X):Host:{host.CharacterId}-Guest:{guest.CharacterId}: store threw {ex.GetType().Name}: {ex.Message}");
            return (InterServerOpcode.PvpcmdMatchUpdateAckCancel, PvpMessages.EncodeMatchUpdateAck(zone));
        }
    }

    private (InterServerOpcode Opcode, byte[] Body) RewardItem(InterServerFrame frame, MasterContext ctx)
    {
        var request = PvpMessages.DecodeRewardRequest(frame.Body);
        var header = request.Header;
        try
        {
            if (_characters.GetCharacterById(header.OwnerId) is null)
            {
                ctx.Log($"PvPGameManager::OnRewardItem Invalid owner UID:owner:{header.OwnerId}");
                ctx.Log("PVPCMD_REWARD_ITEM_ACK_CANCEL");
                return (InterServerOpcode.PvpcmdRewardItemAckCancel, PvpMessages.EncodeRewardAckCancel(header));
            }
            var executed = PvpRewardOperations.Execute(_items, header.OwnerId, request.Operations);
            ctx.Log($"PVPCMD_REWARD_ITEM_ACK_OK:owner:{header.OwnerId}");
            return (InterServerOpcode.PvpcmdRewardItemAckOk, PvpMessages.EncodeRewardAckOk(header, executed));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log($"PVPCMD_REWARD_ITEM_ACK_CANCEL:owner:{header.OwnerId}: store threw {ex.GetType().Name}: {ex.Message}");
            return (InterServerOpcode.PvpcmdRewardItemAckCancel, PvpMessages.EncodeRewardAckCancel(header));
        }
    }
}
