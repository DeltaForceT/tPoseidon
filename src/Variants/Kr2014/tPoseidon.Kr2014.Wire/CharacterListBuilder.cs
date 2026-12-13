using System.Text;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;

namespace tPoseidon.Kr2014.Wire;

public static class CharacterListBuilder
{
    public const int EntryWidth = CharacterListPacket.EntryWidth;

    internal const int CharIdOffset = 0x00;
    internal const int SlotOffset = 0x08;
    internal const int NameRegionOffset = 0x09;
    internal const int NameRegionBytes = 0x21 - 0x09;
    internal const int FirstJobSpeciesOffset = 0x1D;
    private const int SecondJobClassOffset = 0x1F;
    internal const int FTypeOffset = 0x21;
    private const int SpeciesMirrorOffset = 0x22;
    private const int SecondJobMirrorOffset = 0x23;
    internal const int JobTierOffset = 0x24;
    internal const int HairOffset = 0x25;
    private const int MoneyOffset = 0x27;
    internal const int LevelOffset = 0x2B;
    private const int EquipBlockOffset = 0x2D;
    private const int GuildStateOffset = 0x89;
    private const int GuildChiefOffset = 0x8A;
    private const int TutorialStepOffset = 0x8B;
    private const int SecondJobHairOffset = 0x26;
    private const int ThirdJobTypeOffset = 0x8C;
    private const int ThirdJobOffset = 0x8E;
    private const int ThirdJobHairOffset = 0x8F;
    internal const int HackIndexOffset = 0x90;
    public const int RecordBytes = 154;

        public static CharacterListPacket Build(
        IReadOnlyList<Character> characters,
        IItemStore? itemStore = null,
        byte slotQuota = 8,
        uint padlockState = 0,
        Func<Item, IReadOnlyList<ItemProperty>>? itemProperties = null,
        IReadOnlyDictionary<ulong, byte>? hackIndexes = null)
    {
        ArgumentNullException.ThrowIfNull(characters);
        if (characters.Count > byte.MaxValue)
        {
            throw new ArgumentException(
                $"Char list supports max {byte.MaxValue} entries, got {characters.Count}.",
                nameof(characters));
        }

        var sorted = characters.OrderBy(c => c.Slot).ToArray();
        var entries = new CharacterListPacket.Entry[sorted.Length];
        for (var i = 0; i < sorted.Length; i++)
        {
            entries[i] = new CharacterListPacket.Entry
            {
                Raw = BuildEntry(sorted[i], itemStore, itemProperties, hackIndexes is not null && hackIndexes.TryGetValue(sorted[i].CharacterId, out var hack) ? hack : (byte)0),
                Name = sorted[i].Name,
            };
        }
        return new CharacterListPacket
        {
            Entries = entries,
            Trailer = CharacterListPacket.TrailerWithSlotQuota(slotQuota, padlockState),
        };
    }

    public static byte[] BuildRecord(Character character, IItemStore? itemStore, Func<Item, IReadOnlyList<ItemProperty>>? itemProperties, byte hackIndex)
    {
        var entry = BuildEntry(character, itemStore, itemProperties, hackIndex);
        return entry.AsSpan(0, RecordBytes).ToArray();
    }

    private static byte[] BuildEntry(Character character, IItemStore? itemStore, Func<Item, IReadOnlyList<ItemProperty>>? itemProperties, byte hackIndex)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (character.Name.Length == 0)
        {
            throw new InvalidOperationException("Character.Name must be non-empty.");
        }

        var entry = new byte[EntryWidth];

        WriteUInt64Le(entry, CharIdOffset, character.CharacterId);
        entry[SlotOffset] = character.Slot;

        var nameBytes = ClientText.Encoding.GetBytes(character.Name);
        if (nameBytes.Length >= NameRegionBytes)
        {
            throw new InvalidOperationException(
                $"Character name '{character.Name}' is {nameBytes.Length} bytes; max is {NameRegionBytes - 1} (plus NUL).");
        }
        Array.Copy(nameBytes, 0, entry, NameRegionOffset, nameBytes.Length);

        if (character.AccountLabel.Length > 0)
        {
            var labelBytes = ClientText.Encoding.GetBytes(character.AccountLabel);
            var labelStart = NameRegionOffset + nameBytes.Length + 1;
            var maxLabelBytes = NameRegionBytes - (nameBytes.Length + 1);
            if (labelBytes.Length >= maxLabelBytes)
            {
                throw new InvalidOperationException(
                    $"AccountLabel '{character.AccountLabel}' too long for remaining {maxLabelBytes - 1} bytes.");
            }
            Array.Copy(labelBytes, 0, entry, labelStart, labelBytes.Length);
        }

        WriteUInt16Le(entry, FirstJobSpeciesOffset, (ushort)character.Species);

        var secondJobClass = character.Job2 != 0 ? OccupationRules.SecondJobTypeOf(character) : (ushort)0;
        WriteUInt16Le(entry, SecondJobClassOffset, secondJobClass);

        entry[FTypeOffset] = (byte)((byte)character.FType - 1);
        entry[SpeciesMirrorOffset] = (byte)character.Species;
        entry[SecondJobMirrorOffset] = (byte)(secondJobClass & 0xFF);
        entry[JobTierOffset] = OccupationRules.LookStateOf(character);
        entry[HairOffset] = (byte)character.Hair;
        entry[SecondJobHairOffset] = (byte)character.Hair2;
        WriteUInt16Le(entry, ThirdJobTypeOffset, OccupationRules.ThirdJobTypeOf(character));
        entry[ThirdJobOffset] = character.Job3;
        entry[ThirdJobHairOffset] = (byte)character.Hair3;
        WriteUInt32Le(entry, MoneyOffset, WireLimits.Int32FieldUnsigned(character.Money));
        WriteUInt16Le(entry, LevelOffset, character.Level);

        entry[GuildStateOffset] = (byte)character.GuildState;
        entry[GuildChiefOffset] = character.IsGuildChief ? (byte)1 : (byte)0;
        entry[TutorialStepOffset] = character.TutorialStep;
        entry[HackIndexOffset] = hackIndex;

        var worn = new uint[EquipmentSlot.Count];
        worn[EquipmentSlot.Ear] = character.StarterEarItemIndex;
        worn[EquipmentSlot.Tail] = character.StarterTailItemIndex;
        if (itemStore is not null)
        {
            foreach (var item in itemStore.GetForCharacterBySlotKind(character.CharacterId, SlotKind.Equipment))
            {
                if (item.SlotPosition >= EquipmentSlot.Count)
                {
                    continue;
                }
                var appearance = itemProperties is null ? null : PlayerSpawnLoginPacket.AppearanceOf(itemProperties(item));
                worn[item.SlotPosition] = appearance ?? (uint)item.ItemIndex;
            }
        }
        for (var position = 0; position < worn.Length; position++)
        {
            WriteUInt32Le(entry, EquipBlockOffset + position * sizeof(uint), worn[position]);
        }

        return entry;
    }

    private static void WriteUInt16Le(byte[] buf, int offset, ushort value)
    {
        buf[offset] = (byte)(value & 0xFF);
        buf[offset + 1] = (byte)((value >> 8) & 0xFF);
    }

    private static void WriteUInt32Le(byte[] buf, int offset, uint value)
    {
        buf[offset] = (byte)(value & 0xFF);
        buf[offset + 1] = (byte)((value >> 8) & 0xFF);
        buf[offset + 2] = (byte)((value >> 16) & 0xFF);
        buf[offset + 3] = (byte)((value >> 24) & 0xFF);
    }

    private static void WriteUInt64Le(byte[] buf, int offset, ulong value)
    {
        for (var i = 0; i < 8; i++)
        {
            buf[offset + i] = (byte)((value >> (i * 8)) & 0xFF);
        }
    }
}
