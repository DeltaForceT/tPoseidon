using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class LeaveZoneHandler : IInterServerHandler
{
    private const int TicketLimit = 0x8000;
    private const ulong ExpiryMarginFileTime = 600_000_000UL;

    private readonly ICharStore _chars;
    private readonly IItemStore? _items;
    private readonly ISkillStore? _skills;
    private readonly IAwakeningStore? _awakening;
    private readonly ICoupleRulesStore? _couples;

    public LeaveZoneHandler(
        ICharStore chars,
        IItemStore? items = null,
        ISkillStore? skills = null,
        IAwakeningStore? awakening = null,
        ICoupleRulesStore? couples = null)
    {
        _chars = chars ?? throw new ArgumentNullException(nameof(chars));
        _items = items;
        _skills = skills;
        _awakening = awakening;
        _couples = couples;
    }

    public async ValueTask HandleAsync(MasterServerSession session, InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        var source = frame.Header.SourceServerIndex;
        LeaveZoneRequest leave;
        try
        {
            leave = LeaveZoneRequest.DecodeBody(frame.Body);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log($"bad LeaveZone request body from idx={source}: {ex.Message}");
            await ZoneHandoffReplies.SendCancelAsync(ctx, source, frame.Header.RequestId, frame.Header.CharUid, ct).ConfigureAwait(false);
            return;
        }

        async ValueTask RefuseAsync(string why)
        {
            ctx.Log($"LeaveZone char 0x{leave.CharUid:X16} -> zone {leave.ToZone} refused ({why}); sent McmdLeaveZoneAckCancel");
            await ZoneHandoffReplies.SendCancelAsync(ctx, source, leave.ClientIndex, leave.CharUid, ct).ConfigureAwait(false);
        }

        if (leave.CharUid == 0)
        {
            await RefuseAsync("character uid 0").ConfigureAwait(false);
            return;
        }

        if (!ZoneTransferRules.ZoneConfigured(leave.ToZone))
        {
            await RefuseAsync("zone is not configured").ConfigureAwait(false);
            return;
        }

        var held = ctx.Characters.FindOrLoad(leave.CharUid, _chars);
        if (held is null)
        {
            await RefuseAsync("the Master does not hold the character").ConfigureAwait(false);
            return;
        }

        var destTarget = ctx.ResolveGameServer(leave.ToZone);
        var destIdx = destTarget.ServerIndex;
        if (!ctx.Host.TryGetSibling(destIdx, out _))
        {
            if (destIdx == ServerIdentity.Game2.ServerIndex &&
                ctx.Host.TryGetSibling(ServerIdentity.Game1.ServerIndex, out _))
            {
                destIdx = ServerIdentity.Game1.ServerIndex;
            }
            else
            {
                await RefuseAsync("the destination game server is not connected").ConfigureAwait(false);
                return;
            }
        }

        _chars.RecordCharacterLoad(leave.CharUid);
        var character = _chars.GetCharacterById(leave.CharUid);
        if (character is null)
        {
            await RefuseAsync("the character row could not be loaded").ConfigureAwait(false);
            return;
        }

        var ticket = (uint)Random.Shared.Next(1, TicketLimit);
        var awakening = _awakening?.GetOrCreate(leave.CharUid);
        var record = MasterCharacterRecord.From(
            character,
            awakening?.SoulSeedFlag ?? 0,
            awakening?.AwakeningFlag ?? 0,
            _couples?.LoadForCharacter(leave.CharUid)?.CoupleCode ?? 0) with
        {
            Zone = leave.ToZone,
            PositionX = leave.StartX,
            PositionY = leave.StartY,
        };

        var (worn, bag) = ItemRows(leave.CharUid);
        var prepare = new PrepareEnteringZone
        {
            SourceServerIndex = source,
            ClientIndex = leave.ClientIndex,
            FromZone = leave.FromZone,
            ChangeType = leave.ChangeType,
            ChangeArgument = leave.ChangeArgument,
            Ticket = ticket,
            Character = record,
            WornItems = worn,
            BagItems = bag,
            Skills = SkillRows(leave.CharUid),
            Carried = leave.Carried,
        };

        byte[] prepareBody;
        try
        {
            prepareBody = prepare.EncodeBody();
        }
        catch (Exception ex) when (ex is InvalidPacketException or ArgumentException or OverflowException)
        {
            await RefuseAsync($"the character cannot be written in the KR record layout: {ex.Message}").ConfigureAwait(false);
            return;
        }

        held.BeginTransfer(new PendingZoneTransfer(
            source, leave.ClientIndex, destIdx, leave.ToZone, leave.StartX, leave.StartY, leave.ChangeType, ticket));
        var sent = await ZoneHandoffReplies.SendToServerAsync(
            ctx,
            destIdx,
            ZoneHandoffReplies.Frame(InterServerOpcode.McmdPrepareEnteringZone, destIdx, leave.CharUid, 0, prepareBody),
            ct).ConfigureAwait(false);
        if (!sent)
        {
            held.CancelTransfer();
            await RefuseAsync("the destination game server could not be reached").ConfigureAwait(false);
            return;
        }
        ctx.Log($"LeaveZone char 0x{leave.CharUid:X16} zone {leave.FromZone} -> {leave.ToZone}; sent McmdPrepareEnteringZone to idx={destIdx} ticket 0x{ticket:X4}");
    }

    private (List<ZoneItemRow> Worn, List<ZoneItemRow> Bag) ItemRows(ulong charUid)
    {
        var worn = new List<ZoneItemRow>();
        var bag = new List<ZoneItemRow>();
        if (_items is null) return (worn, bag);
        var nowFileTime = FileTime(DateTimeOffset.UtcNow);
        foreach (var item in _items.GetAllForCharacter(charUid).OrderBy(i => i.SlotKind).ThenBy(i => i.ItemUid))
        {
            if (item.SlotKind is not (SlotKind.Equipment or SlotKind.Inventory)) continue;
            if (!MasterItemInfo.IsKnownClass(item.ItemClass)) continue;
            var breaked = FileTime(item.BreakedAt);
            var isWorn = item.SlotKind == SlotKind.Equipment;
            if (!isWorn && breaked != 0 && breaked < nowFileTime + ExpiryMarginFileTime) breaked = 0;
            var row = new ZoneItemRow(
                item.ItemClass,
                (uint)item.ItemIndex,
                item.ItemUid,
                (ushort)item.ItemAttr,
                item.RefineLevel,
                item.RefineState,
                item.ItemSlot,
                breaked,
                item.SlotPosition);
            if (isWorn) worn.Add(row);
            else bag.Add(row);
        }
        return (worn, bag);
    }

    private List<ZoneSkillRow> SkillRows(ulong charUid) =>
        _skills is null
            ? []
            : _skills.GetForCharacter(charUid)
                .Select(s => new ZoneSkillRow((ushort)s.SkillId, (byte)s.SkillLevel))
                .ToList();

    private static ulong FileTime(DateTimeOffset time) =>
        time.Year >= 2035 ? 0UL : (ulong)Math.Max(0L, time.UtcDateTime.Ticks - 504911232000000000L);
}
