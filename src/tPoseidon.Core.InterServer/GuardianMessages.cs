using tPoseidon.Core.Data;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public sealed record GuardianOrderChange(ulong GuardianUid, GuardianSkill Skill, bool Remove);

public sealed record GuardianStatusUpdate(ulong GuardianUid, short Level, int SkillPoint, IReadOnlyList<short> StatPoints);

public sealed record GuardianStateUpdate(ulong GuardianUid, int Exp, int Gauge);

public sealed record GuardianCardSave(ulong GuardianUid, int SkillPoint, int UpdateCount, IReadOnlyList<GuardianSkill> Cards, EquipStatusUpgrade Items);

public sealed record GuardianSlotExtend(int NewSlotMax, EquipStatusUpgrade Item);

public sealed record GuardianSlotExtendResult(EquipStatusUpgradeResult Item, int NewSlotMax);

public sealed record GuardianSlotExtendOutcome(GuardianSlotExtendResult? Result, int Error)
{
    public bool Succeeded => Result is not null;
}

public sealed record GuardianRename(ulong GuardianUid, string Name, EquipStatusUpgrade Item);

public sealed record GuardianRuneEquip(ulong GuardianUid, GuardianSkill Rune, EquipStatusUpgrade Item);

public static class GuardianMessages
{
    public static byte[] EncodeLogin(GuardianLogin login)
    {
        ArgumentNullException.ThrowIfNull(login);
        var w = new PacketWriter(256);
        w.WriteByte(login.Awakened ? (byte)1 : (byte)0);
        w.WriteInt16(login.SlotMaxCount);
        w.WriteUInt16((ushort)login.Guardians.Count);
        foreach (var guardian in login.Guardians)
        {
            w.WriteUInt64(guardian.GuardianUid);
            w.WriteInt16(guardian.GuardianType);
            w.WriteByte(guardian.SlotNum);
            w.WriteByte(guardian.Equipped ? (byte)1 : (byte)0);
            w.WriteString(guardian.Name);
            w.WriteByte(guardian.RareType);
        }
        WriteOptionalState(w, login.Equipped);
        return w.ToArray();
    }

    public static GuardianLogin DecodeLogin(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var awakened = r.ReadByte() != 0;
        var slotMax = r.ReadInt16();
        var count = r.ReadUInt16();
        var guardians = new List<GuardianSummary>(count);
        for (var i = 0; i < count; i++)
        {
            guardians.Add(new GuardianSummary(r.ReadUInt64(), r.ReadInt16(), r.ReadByte(), r.ReadByte() != 0, r.ReadString(), r.ReadByte()));
        }
        return new GuardianLogin(awakened, slotMax, guardians, ReadOptionalState(ref r));
    }

    public static byte[] EncodeState(GuardianState state) => GuardianEquipBlock.Encode(state);

    public static GuardianState? DecodeState(ReadOnlySpan<byte> body) => GuardianEquipBlock.Decode(body);

    public static byte[] EncodeRename(GuardianRename rename)
    {
        ArgumentNullException.ThrowIfNull(rename);
        var w = new PacketWriter(96);
        w.WriteUInt64(rename.GuardianUid);
        w.WriteString(rename.Name);
        w.WriteBytes(EquipStatusUpgradeMessages.EncodeRequest(rename.Item));
        return w.ToArray();
    }

    public static GuardianRename DecodeRename(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var guardianUid = r.ReadUInt64();
        var name = r.ReadString();
        return new GuardianRename(guardianUid, name, EquipStatusUpgradeMessages.DecodeRequest(body[r.Position..]));
    }

    public static byte[] EncodeSlotExtend(GuardianSlotExtend request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var w = new PacketWriter(64);
        w.WriteInt32(request.NewSlotMax);
        w.WriteBytes(EquipStatusUpgradeMessages.EncodeRequest(request.Item));
        return w.ToArray();
    }

    public static GuardianSlotExtend DecodeSlotExtend(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var newSlotMax = r.ReadInt32();
        return new GuardianSlotExtend(newSlotMax, EquipStatusUpgradeMessages.DecodeRequest(body[r.Position..]));
    }

    public static byte[] EncodeSlotExtendResult(GuardianSlotExtendResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var w = new PacketWriter(64);
        w.WriteBytes(EquipStatusUpgradeMessages.EncodeResult(result.Item));
        w.WriteInt32(result.NewSlotMax);
        return w.ToArray();
    }

    public static GuardianSlotExtendResult DecodeSlotExtendResult(ReadOnlySpan<byte> body)
    {
        var tail = body.Length - sizeof(int);
        return new GuardianSlotExtendResult(EquipStatusUpgradeMessages.DecodeResult(body[..tail]), new PacketReader(body[tail..]).ReadInt32());
    }

    public static byte[] EncodeRuneEquip(GuardianRuneEquip equip)
    {
        ArgumentNullException.ThrowIfNull(equip);
        var w = new PacketWriter(64);
        w.WriteUInt64(equip.GuardianUid);
        w.WriteInt32(equip.Rune.SkillId);
        w.WriteByte(equip.Rune.FType);
        w.WriteInt16(equip.Rune.Level);
        w.WriteByte(equip.Rune.Slot);
        w.WriteBytes(EquipStatusUpgradeMessages.EncodeRequest(equip.Item));
        return w.ToArray();
    }

    public static GuardianRuneEquip DecodeRuneEquip(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var guardianUid = r.ReadUInt64();
        var skillId = r.ReadInt32();
        var fType = r.ReadByte();
        var level = r.ReadInt16();
        var slot = r.ReadByte();
        return new GuardianRuneEquip(guardianUid, new GuardianSkill(skillId, GuardianSkillType.Special, fType, level, slot), EquipStatusUpgradeMessages.DecodeRequest(body[r.Position..]));
    }

    public static byte[] EncodeCardSave(GuardianCardSave save)
    {
        ArgumentNullException.ThrowIfNull(save);
        var w = new PacketWriter(32 + save.Cards.Count * 12);
        w.WriteUInt64(save.GuardianUid);
        w.WriteUInt32((uint)save.SkillPoint);
        w.WriteUInt32((uint)save.UpdateCount);
        w.WriteNulTerminated(string.Join("||", save.Cards.Select(card => $"{card.FType}|{card.SkillId}|{card.Level}|{card.Slot}")), System.Text.Encoding.ASCII);
        WriteCardInfos(w, save.Items.Items);
        return w.ToArray();
    }

    public static GuardianCardSave DecodeCardSave(ulong charUid, ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var guardianUid = r.ReadUInt64();
        var skillPoint = checked((int)r.ReadUInt32());
        var updateCount = checked((int)r.ReadUInt32());
        var list = r.ReadNulTerminated(System.Text.Encoding.ASCII);
        var cards = new List<GuardianSkill>();
        foreach (var entry in list.Split("||", StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = entry.Split('|');
            if (fields.Length != 4) throw new InvalidDataException($"card slot entry '{entry}' does not have four fields");
            cards.Add(new GuardianSkill(int.Parse(fields[1]), GuardianSkillType.Card, byte.Parse(fields[0]), short.Parse(fields[2]), byte.Parse(fields[3])));
        }
        var items = ReadCardInfos(ref r);
        return new GuardianCardSave(guardianUid, skillPoint, updateCount, cards,
            new EquipStatusUpgrade(charUid, 0, tPoseidon.Core.Game.Monsters.PickupRules.BagCapacity, items));
    }

    public static byte[] EncodeCardAnswer(IReadOnlyList<EquipUpgradeItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var w = new PacketWriter(1 + items.Count * 24);
        WriteCardInfos(w, items);
        return w.ToArray();
    }

    public static IReadOnlyList<EquipUpgradeItem> DecodeCardAnswer(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        return ReadCardInfos(ref r);
    }

    private static void WriteCardInfos(PacketWriter w, IReadOnlyList<EquipUpgradeItem> items)
    {
        w.WriteByte((byte)items.Count);
        foreach (var item in items)
        {
            var op = item.Action switch
            {
                EquipUpgradeAction.Update => MasterItemOp.Update,
                EquipUpgradeAction.Delete => MasterItemOp.Delete,
                _ => throw new ArgumentException("a card save changes or removes bag items and never creates one", nameof(items)),
            };
            new MasterItemInfo(op, item.ItemClass, checked((uint)item.ItemIndex), item.ItemUid, item.Count, (byte)item.RefineType, item.RefineLevel, item.RefineState, item.Slot).WriteTo(w);
        }
    }

    private static List<EquipUpgradeItem> ReadCardInfos(ref PacketReader r)
    {
        var count = r.ReadByte();
        var items = new List<EquipUpgradeItem>(count);
        for (var i = 0; i < count; i++)
        {
            var info = MasterItemInfo.ReadFrom(ref r);
            var action = info.Op switch
            {
                MasterItemOp.Update => EquipUpgradeAction.Update,
                MasterItemOp.Delete => EquipUpgradeAction.Delete,
                _ => throw new InvalidDataException($"a card save carries update or delete records, not op {(byte)info.Op}"),
            };
            items.Add(new EquipUpgradeItem(action, info.ItemUid, checked((int)info.ItemIndex), info.ItemClass, info.ItemAttr, info.ItemSlot, info.RefineType, info.RefineLevel, info.RefineState));
        }
        return items;
    }

    public static byte[] EncodeUid(ulong guardianUid)
    {
        var w = new PacketWriter(sizeof(ulong));
        w.WriteUInt64(guardianUid);
        return w.ToArray();
    }

    public static ulong DecodeUid(ReadOnlySpan<byte> body) => new PacketReader(body).ReadUInt64();

    public const int SkillRecordSize = 9;
    public const int StatPointCount = 12;

    public static byte[] EncodeSkillRecord(GuardianSkill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        var w = new PacketWriter(SkillRecordSize);
        WriteSkillRecord(w, skill);
        return w.ToArray();
    }

    public static byte[] EncodeOrder(GuardianOrderChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var w = new PacketWriter(sizeof(ulong) + SkillRecordSize + 1);
        w.WriteUInt64(change.GuardianUid);
        WriteSkillRecord(w, change.Skill);
        w.WriteByte(change.Remove ? (byte)1 : (byte)0);
        return w.ToArray();
    }

    public static GuardianOrderChange DecodeOrder(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var guardianUid = r.ReadUInt64();
        var skill = ReadSkillRecord(ref r);
        return new GuardianOrderChange(guardianUid, skill, r.ReadByte() != 0);
    }

    public static byte[] EncodeOrderAck(GuardianOrderChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var w = new PacketWriter(SkillRecordSize + 1);
        WriteSkillRecord(w, change.Skill);
        w.WriteByte(change.Remove ? (byte)1 : (byte)0);
        return w.ToArray();
    }

    public static byte[] EncodeStatus(ulong characterId, GuardianStatusUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);
        var w = new PacketWriter(8 + 8 + 2 + 1 + StatPointCount * sizeof(short));
        w.WriteUInt64(characterId);
        w.WriteUInt64(update.GuardianUid);
        w.WriteInt16(update.Level);
        w.WriteByte((byte)Math.Clamp(update.SkillPoint, 0, byte.MaxValue));
        for (var i = 0; i < StatPointCount; i++) w.WriteInt16(i < update.StatPoints.Count ? update.StatPoints[i] : (short)0);
        return w.ToArray();
    }

    public static (ulong CharacterId, GuardianStatusUpdate Update) DecodeStatus(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var characterId = r.ReadUInt64();
        var uid = r.ReadUInt64();
        var level = r.ReadInt16();
        var skillPoint = r.ReadByte();
        var points = new short[StatPointCount];
        for (var i = 0; i < points.Length; i++) points[i] = r.ReadInt16();
        return (characterId, new GuardianStatusUpdate(uid, level, skillPoint, points));
    }

    public static byte[] EncodeStateUpdate(ulong characterId, GuardianStateUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);
        var w = new PacketWriter(24);
        w.WriteUInt64(characterId);
        w.WriteUInt64(update.GuardianUid);
        w.WriteInt32(update.Exp);
        w.WriteInt32(update.Gauge);
        return w.ToArray();
    }

    public static (ulong CharacterId, GuardianStateUpdate Update) DecodeStateUpdate(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var characterId = r.ReadUInt64();
        return (characterId, new GuardianStateUpdate(r.ReadUInt64(), r.ReadInt32(), r.ReadInt32()));
    }

    private static void WriteSkillRecord(PacketWriter w, GuardianSkill skill)
    {
        w.WriteInt32(skill.SkillId);
        w.WriteByte((byte)skill.Type);
        w.WriteByte(skill.FType);
        w.WriteInt16(skill.Level);
        w.WriteByte(skill.Slot);
    }

    private static GuardianSkill ReadSkillRecord(ref PacketReader r)
    {
        var skillId = r.ReadInt32();
        var type = (GuardianSkillType)r.ReadByte();
        var fType = r.ReadByte();
        var level = r.ReadInt16();
        return new GuardianSkill(skillId, type, fType, level, r.ReadByte());
    }

    private static void WriteOptionalState(PacketWriter w, GuardianState? state)
    {
        w.WriteByte(state is null ? (byte)0 : (byte)1);
        if (state is null) return;
        w.WriteUInt64(state.GuardianUid);
        w.WriteByte(state.SlotNum);
        w.WriteInt16(state.GuardianType);
        w.WriteString(state.Name);
        w.WriteInt16(state.Level);
        w.WriteByte(state.FType);
        w.WriteByte(state.RareType);
        w.WriteByte(state.TitleIndex);
        w.WriteByte(state.PtsP);
        w.WriteByte(state.PtsM);
        w.WriteByte(state.PtsS);
        w.WriteByte(state.PtsC);
        w.WriteByte((byte)state.StatPoints.Count);
        foreach (var point in state.StatPoints) w.WriteInt16(point);
        w.WriteInt32(state.Exp);
        w.WriteInt32(state.Gauge);
        w.WriteInt32(state.SkillPoint);
        w.WriteUInt16((ushort)state.Skills.Count);
        foreach (var skill in state.Skills)
        {
            w.WriteInt32(skill.SkillId);
            w.WriteByte((byte)skill.Type);
            w.WriteByte(skill.FType);
            w.WriteInt16(skill.Level);
            w.WriteByte(skill.Slot);
        }
    }

    private static GuardianState? ReadOptionalState(ref PacketReader r)
    {
        if (r.ReadByte() == 0) return null;
        var uid = r.ReadUInt64();
        var slot = r.ReadByte();
        var type = r.ReadInt16();
        var name = r.ReadString();
        var level = r.ReadInt16();
        var fType = r.ReadByte();
        var rare = r.ReadByte();
        var title = r.ReadByte();
        var p = r.ReadByte();
        var m = r.ReadByte();
        var s = r.ReadByte();
        var c = r.ReadByte();
        var points = new short[r.ReadByte()];
        for (var i = 0; i < points.Length; i++) points[i] = r.ReadInt16();
        var exp = r.ReadInt32();
        var gauge = r.ReadInt32();
        var skillPoint = r.ReadInt32();
        var skills = new GuardianSkill[r.ReadUInt16()];
        for (var i = 0; i < skills.Length; i++)
        {
            skills[i] = new GuardianSkill(r.ReadInt32(), (GuardianSkillType)r.ReadByte(), r.ReadByte(), r.ReadInt16(), r.ReadByte());
        }
        return new GuardianState(uid, slot, type, name, level, fType, rare, title, p, m, s, c, points, exp, gauge, skillPoint, skills);
    }
}
