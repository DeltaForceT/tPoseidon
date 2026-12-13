using tPoseidon.Core.Common;
using tPoseidon.Core.Game.Skills.Effects;

namespace tPoseidon.Core.Net.World;

public sealed record EffectListEntry(byte Group, ushort ActionId, ushort ObjectId, byte SkillSource, ushort SkillId, ushort State, byte[] Body);

public static class EffectList
{
    public const byte PresentFlag = 1;
    public const int GroupCount = 8;
    public const int EntryHeaderSize = 9;
    public const int EmptySize = 1 + GroupCount;

    public static byte[] Write(IReadOnlyList<EffectListEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var w = new PacketWriter(EmptySize + entries.Count * EntryHeaderSize);
        w.WriteByte(PresentFlag);
        for (var group = 0; group < GroupCount; group++)
        {
            var inGroup = entries.Where(entry => entry.Group == group).ToArray();
            if (inGroup.Length > byte.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(entries), $"Effect group {group} holds {inGroup.Length} entries, the count is one byte.");
            }
            w.WriteByte((byte)inGroup.Length);
            foreach (var entry in inGroup)
            {
                w.WriteUInt16(entry.ActionId);
                w.WriteUInt16(entry.ObjectId);
                w.WriteByte(entry.SkillSource);
                w.WriteUInt16(entry.SkillId);
                w.WriteUInt16(entry.State);
                w.WriteBytes(entry.Body);
            }
        }
        return w.ToArray();
    }

    public static IReadOnlyList<EffectListEntry> Read(ReadOnlySpan<byte> data, out int consumed)
    {
        if (data.Length < EmptySize)
        {
            throw new InvalidPacketException($"Effect list {data.Length}B is shorter than the flag and eight counts.");
        }
        if (data[0] != PresentFlag)
        {
            throw new InvalidPacketException($"Effect list flag {data[0]} is not the present flag.");
        }
        var at = 1;
        var entries = new List<EffectListEntry>();
        for (var group = 0; group < GroupCount; group++)
        {
            if (at >= data.Length) throw new InvalidPacketException($"Effect list ends before the count of group {group}.");
            var count = data[at++];
            for (var i = 0; i < count; i++)
            {
                if (data.Length - at < EntryHeaderSize) throw new InvalidPacketException($"Effect list ends inside entry {i} of group {group}.");
                var actionId = (ushort)(data[at] | (data[at + 1] << 8));
                var objectId = (ushort)(data[at + 2] | (data[at + 3] << 8));
                var source = data[at + 4];
                var skillId = (ushort)(data[at + 5] | (data[at + 6] << 8));
                var state = (ushort)(data[at + 7] | (data[at + 8] << 8));
                at += EntryHeaderSize;
                var bodyLength = EffectBodies.LengthOf(actionId, data[at..])
                    ?? throw new InvalidPacketException($"Effect list entry for action {actionId} has no known body layout.");
                if (data.Length - at < bodyLength) throw new InvalidPacketException($"Effect list ends inside the body of action {actionId}.");
                entries.Add(new EffectListEntry((byte)group, actionId, objectId, source, skillId, state, data.Slice(at, bodyLength).ToArray()));
                at += bodyLength;
            }
        }
        consumed = at;
        return entries;
    }

    public static IReadOnlyList<EffectListEntry> HeldBy(IEnumerable<SkillEffect> held)
    {
        ArgumentNullException.ThrowIfNull(held);
        var entries = new List<EffectListEntry>();
        foreach (var effect in held.OrderBy(effect => effect.Sequence))
        {
            if (effect.EsClass is < 0 or >= GroupCount) continue;
            if (!effect.IsApplied || effect.EndRequested || effect.Pending) continue;
            if (effect.ObjectId == SkillFrames.NoEffectObject) continue;
            if (!EffectBodies.TryWrite(effect, out var body)) continue;
            entries.Add(new EffectListEntry(
                (byte)effect.EsClass, (ushort)effect.Kind.ActionId, effect.ObjectId, SkillFrames.SkillSource,
                (ushort)effect.SkillId, effect.Kind.HeaderState, body));
        }
        return entries;
    }
}
