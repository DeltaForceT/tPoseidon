using tPoseidon.Core.Data;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public static class GuardianGiftMessages
{
    public static byte[] EncodeGift(GuardianGift gift)
    {
        ArgumentNullException.ThrowIfNull(gift);
        var w = new PacketWriter(96);
        w.WriteString(gift.Name);
        w.WriteInt16(gift.GuardianType);
        w.WriteByte(gift.FType);
        w.WriteByte(gift.RareType);
        w.WriteByte(gift.PtsP);
        w.WriteByte(gift.PtsM);
        w.WriteByte(gift.PtsS);
        w.WriteByte(gift.PtsC);
        w.WriteInt32(gift.SkillPoint);
        w.WriteInt32(gift.SummonSkillId);
        w.WriteByte((byte)gift.Skills.Count);
        foreach (var skill in gift.Skills)
        {
            w.WriteInt32(skill.SkillId);
            w.WriteByte((byte)skill.Type);
            w.WriteByte(skill.FType);
            w.WriteInt16(skill.Level);
            w.WriteByte(skill.Slot);
        }
        return w.ToArray();
    }

    public static GuardianGift DecodeGift(ulong characterId, ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var name = r.ReadString();
        var type = r.ReadInt16();
        var fType = r.ReadByte();
        var rare = r.ReadByte();
        var p = r.ReadByte();
        var m = r.ReadByte();
        var s = r.ReadByte();
        var c = r.ReadByte();
        var skillPoint = r.ReadInt32();
        var summon = r.ReadInt32();
        var skills = new GuardianSkill[r.ReadByte()];
        for (var i = 0; i < skills.Length; i++)
        {
            var id = r.ReadInt32();
            var kind = (GuardianSkillType)r.ReadByte();
            var skillFType = r.ReadByte();
            var level = r.ReadInt16();
            skills[i] = new GuardianSkill(id, kind, skillFType, level, r.ReadByte());
        }
        return new GuardianGift(characterId, name, type, fType, rare, p, m, s, c, skillPoint, summon, skills);
    }

    public static byte[] EncodeResult(GuardianGiftResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var w = new PacketWriter(11);
        w.WriteByte((byte)result.Error);
        w.WriteUInt64(result.GuardianUid);
        w.WriteByte(result.SlotNum);
        w.WriteByte(result.First ? (byte)1 : (byte)0);
        return w.ToArray();
    }

    public static GuardianGiftResult DecodeResult(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var error = (GuardianGiftError)r.ReadByte();
        var uid = r.ReadUInt64();
        var slot = r.ReadByte();
        return new GuardianGiftResult(error, uid, slot, r.ReadByte() != 0);
    }

    public static byte[] EncodeRemove(byte slotNum, int summonSkillId)
    {
        var w = new PacketWriter(5);
        w.WriteByte(slotNum);
        w.WriteInt32(summonSkillId);
        return w.ToArray();
    }

    public static (byte SlotNum, int SummonSkillId) DecodeRemove(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var slot = r.ReadByte();
        return (slot, r.ReadInt32());
    }

    public static byte[] EncodeRemoval(GuardianRemoval removal)
    {
        ArgumentNullException.ThrowIfNull(removal);
        var w = new PacketWriter(19);
        w.WriteByte((byte)removal.Error);
        w.WriteUInt64(removal.GuardianUid);
        w.WriteByte(removal.SlotNum);
        w.WriteByte(removal.NoneLeft ? (byte)1 : (byte)0);
        w.WriteUInt64(removal.EquippedUid);
        return w.ToArray();
    }

    public static GuardianRemoval DecodeRemoval(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var error = (GuardianGiftError)r.ReadByte();
        var uid = r.ReadUInt64();
        var slot = r.ReadByte();
        var none = r.ReadByte() != 0;
        return new GuardianRemoval(error, uid, slot, none, r.ReadUInt64());
    }
}
