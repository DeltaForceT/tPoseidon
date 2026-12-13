using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public sealed record MasterCharacterRecord
{
    public const int Size = 0x17B;
    public const int NameField = 0x14;

    private const long FileTimeEpochTicks = 504911232000000000L;

    public ulong CharUid { get; init; }
    public ulong OwnerAccountId { get; init; }
    public byte Slot { get; init; }
    public string Name { get; init; } = string.Empty;
    public ushort Type { get; init; }
    public byte Job { get; init; }
    public byte FType { get; init; }
    public byte PtsP { get; init; }
    public byte PtsM { get; init; }
    public byte PtsS { get; init; }
    public byte PtsC { get; init; }
    public ulong GenTimeFileTime { get; init; }
    public ushort Type2 { get; init; }
    public byte Job2 { get; init; }
    public ushort Type3 { get; init; }
    public byte Job3 { get; init; }
    public byte SoulSeedFlag { get; init; }
    public byte AwakeningFlag { get; init; }
    public ulong CoupleCode { get; init; }
    public ushort Ap { get; init; }
    public ushort Ac { get; init; }
    public ushort Dx { get; init; }
    public ushort MaxMp { get; init; }
    public ushort Ma { get; init; }
    public ushort Md { get; init; }
    public ushort MaxWt { get; init; }
    public ushort Da { get; init; }
    public ushort Lk { get; init; }
    public ushort MaxHp { get; init; }
    public ushort Dp { get; init; }
    public ushort Hv { get; init; }
    public ushort AttrPoints { get; init; }
    public ushort TmPoint { get; init; }
    public ushort TmLevel { get; init; }
    public ushort Level { get; init; }
    public byte TutorialStep { get; init; }
    public byte State { get; init; }
    public byte Authority { get; init; }
    public ushort Zone { get; init; }
    public int PositionX { get; init; }
    public int PositionY { get; init; }
    public ushort Home { get; init; }
    public uint Money { get; init; }
    public int Hp { get; init; }
    public int Mp { get; init; }
    public uint TmExp { get; init; }
    public uint Exp { get; init; }
    public uint TotalConnectedSeconds { get; init; }
    public byte Hair { get; init; }
    public byte Hair2 { get; init; }
    public byte JobState { get; init; }
    public ushort WarehouseSlots { get; init; }
    public byte Hair3 { get; init; }
    public byte ChangeJobQuestState { get; init; }
    public byte GuildState { get; init; }
    public byte IsGuildChief { get; init; }
    public short KillTodayCount { get; init; }
    public short DeathTodayCount { get; init; }
    public int KillTotalCount { get; init; }
    public int DeathTotalCount { get; init; }

    public static MasterCharacterRecord From(Character character, byte soulSeedFlag = 0, byte awakeningFlag = 0, ulong coupleCode = 0)
    {
        ArgumentNullException.ThrowIfNull(character);
        return new MasterCharacterRecord
        {
            CharUid = character.CharacterId,
            OwnerAccountId = character.OwnerAccountId,
            Slot = character.Slot,
            Name = character.Name,
            Type = (ushort)character.Species,
            Job = character.JobTier,
            FType = (byte)character.FType,
            PtsP = character.PtsP,
            PtsM = character.PtsM,
            PtsS = character.PtsS,
            PtsC = character.PtsC,
            GenTimeFileTime = ToFileTime(character.GenTime),
            Type2 = character.Type2,
            Job2 = character.Job2,
            Type3 = character.Type3,
            Job3 = character.Job3,
            SoulSeedFlag = soulSeedFlag,
            AwakeningFlag = awakeningFlag,
            CoupleCode = coupleCode,
            Ap = character.ApPoints,
            Ac = character.AcPoints,
            Dx = character.DxPoints,
            MaxMp = character.MaxMpPoints,
            Ma = character.MaPoints,
            Md = character.MdPoints,
            MaxWt = character.MaxWtPoints,
            Da = character.DaPoints,
            Lk = character.LkPoints,
            MaxHp = character.MaxHpPoints,
            Dp = character.DpPoints,
            Hv = character.HvPoints,
            AttrPoints = character.AttrPoints,
            TmPoint = character.TmPoint,
            TmLevel = character.TmLevel,
            Level = character.Level,
            TutorialStep = character.TutorialStep,
            State = character.CharState,
            Authority = character.CharAuthority,
            Zone = character.MapId,
            PositionX = character.PositionX,
            PositionY = character.PositionY,
            Home = character.Home,
            Money = (uint)WireLimits.Int32FieldUnsigned(character.Money),
            Hp = WireLimits.SaturateInt32(character.CurrentHp),
            Mp = WireLimits.SaturateInt32(character.CurrentMp),
            TmExp = (uint)WireLimits.Int32FieldUnsigned(character.TmExp),
            Exp = (uint)WireLimits.Int32FieldUnsigned(character.Exp),
            TotalConnectedSeconds = character.TotalConnectedSeconds,
            Hair = (byte)character.Hair,
            Hair2 = (byte)character.Hair2,
            JobState = character.JobState,
            WarehouseSlots = character.WarehouseSlots,
            Hair3 = (byte)character.Hair3,
            ChangeJobQuestState = character.ChangeJobQuestState,
            GuildState = (byte)character.GuildState,
            IsGuildChief = (byte)(character.IsGuildChief ? 1 : 0),
        };
    }

    public byte[] Encode()
    {
        var buffer = new byte[Size];
        var w = new RecordWriter(buffer);
        w.U64(0x00, CharUid);
        w.U64(0x08, OwnerAccountId);
        w.U8(0x10, Slot);
        w.Text(0x11, Name, NameField);
        w.U16(0x25, Type);
        w.U8(0x27, Job);
        w.U8(0x28, FType);
        w.U8(0x29, PtsP);
        w.U8(0x2A, PtsM);
        w.U8(0x2B, PtsS);
        w.U8(0x2C, PtsC);
        w.U64(0x2D, GenTimeFileTime);
        w.U16(0x35, Type2);
        w.U8(0x37, Job2);
        w.U16(0x3C, Type3);
        w.U8(0x3E, Job3);
        w.U8(0x3F, SoulSeedFlag);
        w.U8(0x40, AwakeningFlag);
        w.U64(0x41, CoupleCode);
        w.U16(0x49, Ap);
        w.U16(0x4B, Ac);
        w.U16(0x4D, Dx);
        w.U16(0x4F, MaxMp);
        w.U16(0x51, Ma);
        w.U16(0x53, Md);
        w.U16(0x55, MaxWt);
        w.U16(0x57, Da);
        w.U16(0x59, Lk);
        w.U16(0x5B, MaxHp);
        w.U16(0x5D, Dp);
        w.U16(0x5F, Hv);
        w.U16(0x61, AttrPoints);
        w.U16(0x63, TmPoint);
        w.U16(0x65, TmLevel);
        w.U16(0x67, Level);
        w.U8(0x69, TutorialStep);
        w.U8(0x6A, State);
        w.U8(0x6B, Authority);
        w.U16(0x6C, Zone);
        w.U32(0x6E, (uint)PositionX);
        w.U32(0x72, (uint)PositionY);
        w.U16(0x76, Home);
        w.U32(0x78, Money);
        w.U32(0x7C, (uint)Hp);
        w.U32(0x80, (uint)Mp);
        w.U32(0x84, TmExp);
        w.U32(0x88, Exp);
        w.U32(0x9C, TotalConnectedSeconds);
        w.U8(0xA0, Hair);
        w.U8(0xA1, Hair2);
        w.U8(0xA2, JobState);
        w.U16(0xA3, WarehouseSlots);
        w.U8(0xA5, Hair3);
        w.U8(0xA6, ChangeJobQuestState);
        w.U8(0x16D, GuildState);
        w.U8(0x16E, IsGuildChief);
        w.U16(0x16F, (ushort)KillTodayCount);
        w.U16(0x171, (ushort)DeathTodayCount);
        w.U32(0x173, (uint)KillTotalCount);
        w.U32(0x177, (uint)DeathTotalCount);
        return buffer;
    }

    public static MasterCharacterRecord Decode(ReadOnlySpan<byte> record)
    {
        if (record.Length != Size)
        {
            throw new InvalidPacketException($"character record is {record.Length} bytes; the Master record is {Size}.");
        }
        var r = new RecordReader(record);
        return new MasterCharacterRecord
        {
            CharUid = r.U64(0x00),
            OwnerAccountId = r.U64(0x08),
            Slot = r.U8(0x10),
            Name = r.Text(0x11, NameField),
            Type = r.U16(0x25),
            Job = r.U8(0x27),
            FType = r.U8(0x28),
            PtsP = r.U8(0x29),
            PtsM = r.U8(0x2A),
            PtsS = r.U8(0x2B),
            PtsC = r.U8(0x2C),
            GenTimeFileTime = r.U64(0x2D),
            Type2 = r.U16(0x35),
            Job2 = r.U8(0x37),
            Type3 = r.U16(0x3C),
            Job3 = r.U8(0x3E),
            SoulSeedFlag = r.U8(0x3F),
            AwakeningFlag = r.U8(0x40),
            CoupleCode = r.U64(0x41),
            Ap = r.U16(0x49),
            Ac = r.U16(0x4B),
            Dx = r.U16(0x4D),
            MaxMp = r.U16(0x4F),
            Ma = r.U16(0x51),
            Md = r.U16(0x53),
            MaxWt = r.U16(0x55),
            Da = r.U16(0x57),
            Lk = r.U16(0x59),
            MaxHp = r.U16(0x5B),
            Dp = r.U16(0x5D),
            Hv = r.U16(0x5F),
            AttrPoints = r.U16(0x61),
            TmPoint = r.U16(0x63),
            TmLevel = r.U16(0x65),
            Level = r.U16(0x67),
            TutorialStep = r.U8(0x69),
            State = r.U8(0x6A),
            Authority = r.U8(0x6B),
            Zone = r.U16(0x6C),
            PositionX = (int)r.U32(0x6E),
            PositionY = (int)r.U32(0x72),
            Home = r.U16(0x76),
            Money = r.U32(0x78),
            Hp = (int)r.U32(0x7C),
            Mp = (int)r.U32(0x80),
            TmExp = r.U32(0x84),
            Exp = r.U32(0x88),
            TotalConnectedSeconds = r.U32(0x9C),
            Hair = r.U8(0xA0),
            Hair2 = r.U8(0xA1),
            JobState = r.U8(0xA2),
            WarehouseSlots = r.U16(0xA3),
            Hair3 = r.U8(0xA5),
            ChangeJobQuestState = r.U8(0xA6),
            GuildState = r.U8(0x16D),
            IsGuildChief = r.U8(0x16E),
            KillTodayCount = (short)r.U16(0x16F),
            DeathTodayCount = (short)r.U16(0x171),
            KillTotalCount = (int)r.U32(0x173),
            DeathTotalCount = (int)r.U32(0x177),
        };
    }

    private static ulong ToFileTime(DateTimeOffset time) => (ulong)Math.Max(0L, time.UtcDateTime.Ticks - FileTimeEpochTicks);

    private readonly ref struct RecordWriter(byte[] buffer)
    {
        private readonly byte[] _buffer = buffer;

        public void U8(int offset, byte value) => _buffer[offset] = value;

        public void U16(int offset, ushort value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(_buffer.AsSpan(offset), value);

        public void U32(int offset, uint value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(_buffer.AsSpan(offset), value);

        public void U64(int offset, ulong value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(_buffer.AsSpan(offset), value);

        public void Text(int offset, string value, int field)
        {
            var bytes = ClientText.Encoding.GetBytes(value);
            if (bytes.Length >= field)
            {
                throw new InvalidPacketException($"name encodes to {bytes.Length} bytes; the record field holds {field - 1} and a terminator.");
            }
            bytes.CopyTo(_buffer, offset);
        }
    }

    private readonly ref struct RecordReader(ReadOnlySpan<byte> buffer)
    {
        private readonly ReadOnlySpan<byte> _buffer = buffer;

        public byte U8(int offset) => _buffer[offset];

        public ushort U16(int offset) => System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(_buffer[offset..]);

        public uint U32(int offset) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(_buffer[offset..]);

        public ulong U64(int offset) => System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(_buffer[offset..]);

        public string Text(int offset, int field)
        {
            var span = _buffer.Slice(offset, field);
            var end = span.IndexOf((byte)0);
            return ClientText.Encoding.GetString(end < 0 ? span : span[..end]);
        }
    }
}
