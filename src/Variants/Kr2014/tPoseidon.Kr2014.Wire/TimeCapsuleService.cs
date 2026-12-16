using System.Buffers.Binary;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;

namespace tPoseidon.Kr2014.Wire;

public sealed record TimeCapsuleReply(ushort Opcode, byte[] Payload);

public static class TimeCapsuleFrames
{
    public const ushort CutReasonRequest = 0x07F5;
    public const ushort CouponRequest = 0x07F6;
    public const ushort CouponCount = 0x07F7;
    public const ushort ListRequest = 0x07F8;
    public const ushort List = 0x07F9;
    public const ushort ListFailed = 0x07FA;
    public const ushort IntoRequest = 0x07FB;
    public const ushort IntoOk = 0x07FC;
    public const ushort IntoRefused = 0x07FD;
    public const ushort OutRequest = 0x07FE;
    public const ushort OutOk = 0x07FF;
    public const ushort OutRefused = 0x0800;

    public const uint IntoLocalFailure = 0x434;
    public const uint OutNoFreeSlot = 0x438;
    public const int ListEntryBytes = 98;
    private const int ListNameBytes = 20;
    private const int ListDateBytes = 64;

    public static byte[] CouponCountPayload(int count)
    {
        var payload = new byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, (ushort)count);
        return payload;
    }

    public static byte[] RefusedPayload(uint code)
    {
        var payload = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, code);
        return payload;
    }

    public static byte[] ListPayload(IReadOnlyList<SleepingCharacter> sleeping)
    {
        ArgumentNullException.ThrowIfNull(sleeping);
        var count = Math.Min(sleeping.Count, byte.MaxValue);
        var payload = new byte[sizeof(ushort) + 1 + count * ListEntryBytes];
        payload[sizeof(ushort)] = (byte)count;
        for (var i = 0; i < count; i++)
        {
            var entry = payload.AsSpan(sizeof(ushort) + 1 + i * ListEntryBytes, ListEntryBytes);
            var row = sleeping[i];
            BinaryPrimitives.WriteUInt64LittleEndian(entry, row.CharacterId);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[8..], row.Job);
            WriteText(entry.Slice(10, ListNameBytes), row.Name);
            BinaryPrimitives.WriteInt32LittleEndian(entry[30..], row.Level);
            WriteText(entry.Slice(34, ListDateBytes), row.SleepDate);
        }
        return payload;
    }

    public static byte[] OutOkPayload(byte[] record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var payload = new byte[sizeof(ushort) + record.Length];
        record.CopyTo(payload, sizeof(ushort));
        return payload;
    }

    private static void WriteText(Span<byte> field, string text)
    {
        var bytes = ClientText.Encoding.GetBytes(text);
        var length = Math.Min(bytes.Length, field.Length - 1);
        bytes.AsSpan(0, length).CopyTo(field);
    }
}

public sealed class TimeCapsuleService
{
    private readonly ITimeCapsuleStore _store;
    private readonly IAccountStore _accounts;
    private readonly IItemStore? _items;
    private readonly ICharHackStore _hacks;
    private readonly Func<Item, IReadOnlyList<ItemProperty>>? _itemProperties;
    private readonly Func<uint, int> _slotLimit;

    public TimeCapsuleService(
        ITimeCapsuleStore store,
        IAccountStore accounts,
        IItemStore? items,
        ICharHackStore hacks,
        Func<Item, IReadOnlyList<ItemProperty>>? itemProperties,
        Func<uint, int> slotLimit)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _accounts = accounts ?? throw new ArgumentNullException(nameof(accounts));
        _items = items;
        _hacks = hacks ?? throw new ArgumentNullException(nameof(hacks));
        _itemProperties = itemProperties;
        _slotLimit = slotLimit ?? throw new ArgumentNullException(nameof(slotLimit));
    }

    public TimeCapsuleReply CouponCount(uint accountId) =>
        new(TimeCapsuleFrames.CouponCount, TimeCapsuleFrames.CouponCountPayload(_store.CouponsRemaining(accountId)));

    public TimeCapsuleReply List(uint accountId) =>
        new(TimeCapsuleFrames.List, TimeCapsuleFrames.ListPayload(_store.ListSleeping(accountId)));

    public TimeCapsuleReply Into(uint accountId, ReadOnlySpan<byte> payload)
    {
        var characterId = ReadUInt64(payload);
        if (!_accounts.GetCharactersForAccount(accountId).Any(c => c.CharacterId == characterId))
        {
            return Refused(TimeCapsuleFrames.IntoRefused, TimeCapsuleFrames.IntoLocalFailure);
        }
        var error = _store.Sleep(accountId, characterId);
        return error == 0
            ? new TimeCapsuleReply(TimeCapsuleFrames.IntoOk, TimeCapsuleFrames.CouponCountPayload(_store.CouponsRemaining(accountId)))
            : Refused(TimeCapsuleFrames.IntoRefused, (uint)error);
    }

    public TimeCapsuleReply Out(uint accountId, ReadOnlySpan<byte> payload)
    {
        var characterId = ReadUInt64(payload);
        var name = ReadText(payload, sizeof(ulong));
        var used = _accounts.GetCharactersForAccount(accountId).Select(c => (int)c.Slot).ToHashSet();
        var slot = CharacterSlotRules.FirstFreeSlot(_slotLimit(accountId), used);
        if (slot < 0)
        {
            return Refused(TimeCapsuleFrames.OutRefused, TimeCapsuleFrames.OutNoFreeSlot);
        }
        var outcome = _store.Wake(accountId, characterId, name, (byte)slot);
        if (outcome.Error != 0 || outcome.Character is null)
        {
            return Refused(TimeCapsuleFrames.OutRefused, (uint)outcome.Error);
        }
        var hack = _hacks.HackIndexes([characterId]).GetValueOrDefault(characterId);
        var record = CharacterListBuilder.BuildRecord(outcome.Character, _items, _itemProperties, hack);
        return new TimeCapsuleReply(TimeCapsuleFrames.OutOk, TimeCapsuleFrames.OutOkPayload(record));
    }

    public bool CutReason(uint accountId, ReadOnlySpan<byte> payload)
    {
        var characterId = ReadUInt64(payload);
        if (characterId == 0 || !_accounts.GetCharactersForAccount(accountId).Any(c => c.CharacterId == characterId))
        {
            return false;
        }
        return _hacks.Update(characterId, CutReasons.Cleared) == 0;
    }

    private static TimeCapsuleReply Refused(ushort opcode, uint code) => new(opcode, TimeCapsuleFrames.RefusedPayload(code));

    private static ulong ReadUInt64(ReadOnlySpan<byte> payload) =>
        payload.Length >= sizeof(ulong) ? BinaryPrimitives.ReadUInt64LittleEndian(payload) : 0;

    private static string ReadText(ReadOnlySpan<byte> payload, int offset)
    {
        if (payload.Length <= offset) return string.Empty;
        var rest = payload[offset..];
        var end = rest.IndexOf((byte)0);
        return ClientText.Encoding.GetString(end < 0 ? rest : rest[..end]);
    }
}
