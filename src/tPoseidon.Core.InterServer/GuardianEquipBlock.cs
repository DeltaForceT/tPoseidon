using System.Text;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;

namespace tPoseidon.Core.InterServer;

public static class GuardianEquipBlock
{
    public const int Length = 502;
    public const int NameBytes = 30;
    public const int StatPointCount = 12;
    public const int SkillEntryBytes = 9;
    public const int CardSkillSlots = 8;
    public const int SpecialSkillSlots = 5;
    public const int OrderSkillSlots = 6;

    private const int FTypeOffset = 30;
    private const int RareTypeOffset = 31;
    private const int TitleIndexOffset = 32;
    private const int PtsPOffset = 33;
    private const int UidOffset = 37;
    private const int GuardianTypeOffset = 45;
    private const int SlotNumOffset = 47;
    private const int FoundOffset = 48;
    private const int LevelOffset = 80;
    private const int SkillPointOffset = 82;
    private const int StatPointsOffset = 83;
    private const int ExpOffset = 107;
    private const int GaugeOffset = 111;
    private const int CardSkillsOffset = 115;
    private const int SpecialSkillsOffset = 403;
    private const int OrderSkillsOffset = 448;

    private static Encoding Text => ClientText.Encoding;

    public static byte[] Encode(GuardianState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.StatPoints.Count != StatPointCount)
        {
            throw new ArgumentException($"a guardian block holds {StatPointCount} stat points, got {state.StatPoints.Count}", nameof(state));
        }
        var block = new byte[Length];
        var name = Text.GetBytes(state.Name ?? string.Empty);
        if (name.Length > NameBytes)
        {
            throw new ArgumentException($"guardian name encodes to {name.Length} bytes, the block holds {NameBytes}", nameof(state));
        }
        name.CopyTo(block, 0);
        block[FTypeOffset] = state.FType;
        block[RareTypeOffset] = state.RareType;
        block[TitleIndexOffset] = state.TitleIndex;
        block[PtsPOffset] = state.PtsP;
        block[PtsPOffset + 1] = state.PtsM;
        block[PtsPOffset + 2] = state.PtsS;
        block[PtsPOffset + 3] = state.PtsC;
        WriteUInt64(block, UidOffset, state.GuardianUid);
        WriteUInt16(block, GuardianTypeOffset, unchecked((ushort)state.GuardianType));
        block[SlotNumOffset] = state.SlotNum;
        block[FoundOffset] = 1;
        WriteUInt16(block, LevelOffset, unchecked((ushort)state.Level));
        block[SkillPointOffset] = checked((byte)state.SkillPoint);
        for (var i = 0; i < StatPointCount; i++) WriteUInt16(block, StatPointsOffset + i * 2, unchecked((ushort)state.StatPoints[i]));
        WriteUInt32(block, ExpOffset, unchecked((uint)state.Exp));
        WriteUInt32(block, GaugeOffset, unchecked((uint)state.Gauge));
        foreach (var skill in state.Skills)
        {
            var offset = SkillOffset(skill);
            WriteUInt32(block, offset, unchecked((uint)skill.SkillId));
            block[offset + 4] = (byte)skill.Type;
            block[offset + 5] = skill.FType;
            WriteUInt16(block, offset + 6, unchecked((ushort)skill.Level));
            block[offset + 8] = skill.Slot;
        }
        return block;
    }

    public static GuardianState? Decode(ReadOnlySpan<byte> block)
    {
        if (block.Length != Length)
        {
            throw new InvalidDataException($"a guardian block is {Length} bytes, got {block.Length}");
        }
        if (block[FoundOffset] == 0) return null;
        var nameBytes = block[..NameBytes];
        var end = nameBytes.IndexOf((byte)0);
        var name = Text.GetString(end < 0 ? nameBytes : nameBytes[..end]);
        var points = new short[StatPointCount];
        for (var i = 0; i < points.Length; i++) points[i] = unchecked((short)ReadUInt16(block, StatPointsOffset + i * 2));
        var skills = new List<GuardianSkill>();
        ReadSkills(block, CardSkillsOffset, CardCount, skills);
        ReadSkills(block, SpecialSkillsOffset, SpecialSkillSlots, skills);
        ReadSkills(block, OrderSkillsOffset, OrderSkillSlots, skills);
        return new GuardianState(
            ReadUInt64(block, UidOffset),
            block[SlotNumOffset],
            unchecked((short)ReadUInt16(block, GuardianTypeOffset)),
            name,
            unchecked((short)ReadUInt16(block, LevelOffset)),
            block[FTypeOffset],
            block[RareTypeOffset],
            block[TitleIndexOffset],
            block[PtsPOffset],
            block[PtsPOffset + 1],
            block[PtsPOffset + 2],
            block[PtsPOffset + 3],
            points,
            unchecked((int)ReadUInt32(block, ExpOffset)),
            unchecked((int)ReadUInt32(block, GaugeOffset)),
            block[SkillPointOffset],
            skills);
    }

    private const int CardCount = 32;

    private static int SkillOffset(GuardianSkill skill)
    {
        switch (skill.Type)
        {
            case GuardianSkillType.Card when skill.Slot + skill.FType * CardSkillSlots < CardCount:
                return CardSkillsOffset + (skill.Slot + skill.FType * CardSkillSlots) * SkillEntryBytes;
            case GuardianSkillType.Special when skill.Slot < SpecialSkillSlots:
                return SpecialSkillsOffset + skill.Slot * SkillEntryBytes;
            case GuardianSkillType.Order when skill.Slot < OrderSkillSlots:
                return OrderSkillsOffset + skill.Slot * SkillEntryBytes;
            default:
                throw new ArgumentException($"guardian skill {skill.SkillId} of type {skill.Type} has no block entry for group {skill.FType} slot {skill.Slot}");
        }
    }

    private static void ReadSkills(ReadOnlySpan<byte> block, int offset, int count, List<GuardianSkill> skills)
    {
        for (var i = 0; i < count; i++)
        {
            var entry = offset + i * SkillEntryBytes;
            var id = ReadUInt32(block, entry);
            if (id == 0) continue;
            skills.Add(new GuardianSkill(
                unchecked((int)id),
                (GuardianSkillType)block[entry + 4],
                block[entry + 5],
                unchecked((short)ReadUInt16(block, entry + 6)),
                block[entry + 8]));
        }
    }

    private static void WriteUInt16(byte[] block, int offset, ushort value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(offset), value);

    private static void WriteUInt32(byte[] block, int offset, uint value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(offset), value);

    private static void WriteUInt64(byte[] block, int offset, ulong value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(block.AsSpan(offset), value);

    private static ushort ReadUInt16(ReadOnlySpan<byte> block, int offset) => System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(block[offset..]);

    private static uint ReadUInt32(ReadOnlySpan<byte> block, int offset) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(block[offset..]);

    private static ulong ReadUInt64(ReadOnlySpan<byte> block, int offset) => System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(block[offset..]);
}
