using tPoseidon.Core.Common;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public sealed record LeaveZoneRequest
{
    public required ushort ClientIndex { get; init; }
    public required ulong CharUid { get; init; }
    public required ushort FromZone { get; init; }
    public required ushort ToZone { get; init; }
    public required short StartX { get; init; }
    public required short StartY { get; init; }
    public required byte ChangeType { get; init; }
    public byte ChangeArgument { get; init; }
    public string ServerName { get; init; } = string.Empty;
    public byte[] Carried { get; init; } = [];

    public byte[] EncodeBody()
    {
        var w = new PacketWriter(32 + Carried.Length);
        w.WriteUInt16(ClientIndex);
        w.WriteUInt64(CharUid);
        w.WriteUInt16(FromZone);
        w.WriteUInt16(ToZone);
        w.WriteInt16(StartX);
        w.WriteInt16(StartY);
        w.WriteByte(ChangeType);
        w.WriteByte(ChangeArgument);
        w.WriteNulTerminated(ServerName, ClientText.Encoding);
        w.WriteBytes(Carried);
        return w.ToArray();
    }

    public static LeaveZoneRequest DecodeBody(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var client = r.ReadUInt16();
        var uid = r.ReadUInt64();
        var from = r.ReadUInt16();
        var to = r.ReadUInt16();
        var x = r.ReadInt16();
        var y = r.ReadInt16();
        var type = r.ReadByte();
        var argument = r.ReadByte();
        var server = r.ReadNulTerminated(ClientText.Encoding);
        return new LeaveZoneRequest
        {
            ClientIndex = client,
            CharUid = uid,
            FromZone = from,
            ToZone = to,
            StartX = x,
            StartY = y,
            ChangeType = type,
            ChangeArgument = argument,
            ServerName = server,
            Carried = r.ReadBytes(r.Remaining),
        };
    }
}

public sealed record LeaveZoneAck
{
    public required ushort ClientIndex { get; init; }
    public required ulong CharUid { get; init; }
    public required string ServerUrl { get; init; }
    public required uint ServerPort { get; init; }
    public required string ClientUrl { get; init; }
    public required uint ClientPort { get; init; }
    public required uint Ticket { get; init; }
    public required ushort ToZone { get; init; }
    public required short StartX { get; init; }
    public required short StartY { get; init; }
    public required byte ChangeType { get; init; }

    public byte[] EncodeBody()
    {
        var w = new PacketWriter(48);
        w.WriteUInt16(ClientIndex);
        w.WriteUInt64(CharUid);
        w.WriteNulTerminated(ServerUrl, ClientText.Encoding);
        w.WriteUInt32(ServerPort);
        w.WriteNulTerminated(ClientUrl, ClientText.Encoding);
        w.WriteUInt32(ClientPort);
        w.WriteUInt32(Ticket);
        w.WriteUInt16(ToZone);
        w.WriteInt16(StartX);
        w.WriteInt16(StartY);
        w.WriteByte(ChangeType);
        return w.ToArray();
    }

    public static LeaveZoneAck DecodeBody(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        return new LeaveZoneAck
        {
            ClientIndex = r.ReadUInt16(),
            CharUid = r.ReadUInt64(),
            ServerUrl = r.ReadNulTerminated(ClientText.Encoding),
            ServerPort = r.ReadUInt32(),
            ClientUrl = r.ReadNulTerminated(ClientText.Encoding),
            ClientPort = r.ReadUInt32(),
            Ticket = r.ReadUInt32(),
            ToZone = r.ReadUInt16(),
            StartX = r.ReadInt16(),
            StartY = r.ReadInt16(),
            ChangeType = r.ReadByte(),
        };
    }
}

public sealed record ZoneClientRef(ushort ClientIndex, ulong CharUid)
{
    public byte[] EncodeBody()
    {
        var w = new PacketWriter(10);
        w.WriteUInt16(ClientIndex);
        w.WriteUInt64(CharUid);
        return w.ToArray();
    }

    public static ZoneClientRef DecodeBody(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        return new ZoneClientRef(r.ReadUInt16(), r.ReadUInt64());
    }
}

public sealed record ZoneItemRow(
    byte ItemClass,
    uint ItemIndex,
    ulong ItemUid,
    ushort ItemAttr,
    byte RefineLevel,
    byte RefineState,
    byte ItemSlot,
    ulong BreakedFileTime,
    byte Position = 0)
{
    public bool HasRefine => ItemClass != MasterItemInfo.ConsumableClass;

    internal void WriteTo(PacketWriter w, bool worn)
    {
        if (!MasterItemInfo.IsKnownClass(ItemClass))
        {
            throw new InvalidPacketException($"item class {ItemClass} has no row layout");
        }
        w.WriteByte(ItemClass);
        w.WriteUInt32(ItemIndex);
        w.WriteUInt64(ItemUid);
        w.WriteUInt16(ItemAttr);
        if (HasRefine)
        {
            w.WriteByte(0);
            w.WriteByte(RefineLevel);
            w.WriteByte(RefineState);
            w.WriteByte(ItemSlot);
        }
        w.WriteUInt64(BreakedFileTime);
        if (worn) w.WriteByte(Position);
    }

    internal static ZoneItemRow ReadFrom(ref PacketReader r, bool worn)
    {
        var itemClass = r.ReadByte();
        if (!MasterItemInfo.IsKnownClass(itemClass))
        {
            throw new InvalidPacketException($"item class {itemClass} has no row layout");
        }
        var index = r.ReadUInt32();
        var uid = r.ReadUInt64();
        var attr = r.ReadUInt16();
        byte level = 0, state = 0, slot = 0;
        if (itemClass != MasterItemInfo.ConsumableClass)
        {
            r.ReadByte();
            level = r.ReadByte();
            state = r.ReadByte();
            slot = r.ReadByte();
        }
        var breaked = r.ReadUInt64();
        var position = worn ? r.ReadByte() : (byte)0;
        return new ZoneItemRow(itemClass, index, uid, attr, level, state, slot, breaked, position);
    }
}

public sealed record ZoneSkillRow(ushort SkillId, byte SkillLevel);

public sealed record PrepareEnteringZone
{
    public const int MaxItemRows = 300;
    public const int MaxSkillRows = 0x50;

    public required ushort SourceServerIndex { get; init; }
    public required ushort ClientIndex { get; init; }
    public required ushort FromZone { get; init; }
    public required byte ChangeType { get; init; }
    public byte ChangeArgument { get; init; }
    public required uint Ticket { get; init; }
    public required MasterCharacterRecord Character { get; init; }
    public IReadOnlyList<ZoneItemRow> WornItems { get; init; } = [];
    public IReadOnlyList<ZoneItemRow> BagItems { get; init; } = [];
    public IReadOnlyList<ZoneSkillRow> Skills { get; init; } = [];
    public byte[] Carried { get; init; } = [];

    public ulong CharUid => Character.CharUid;
    public ushort ToZone => Character.Zone;
    public short StartX => (short)Character.PositionX;
    public short StartY => (short)Character.PositionY;

    public byte[] EncodeBody()
    {
        var w = new PacketWriter(MasterCharacterRecord.Size + 64 + Carried.Length);
        w.WriteUInt16(SourceServerIndex);
        w.WriteUInt16(ClientIndex);
        w.WriteUInt16(FromZone);
        w.WriteByte(ChangeType);
        w.WriteByte(ChangeArgument);
        w.WriteUInt16(0);
        w.WriteUInt32(Ticket);
        w.WriteBytes(Character.Encode());
        w.WriteUInt16(checked((ushort)WornItems.Count));
        foreach (var row in WornItems) row.WriteTo(w, worn: true);
        w.WriteUInt16(checked((ushort)BagItems.Count));
        foreach (var row in BagItems) row.WriteTo(w, worn: false);
        w.WriteUInt16(checked((ushort)Skills.Count));
        foreach (var skill in Skills)
        {
            w.WriteUInt16(skill.SkillId);
            w.WriteByte(skill.SkillLevel);
            w.WriteUInt16(0);
        }
        w.WriteBytes(Carried);
        return w.ToArray();
    }

    public static PrepareEnteringZone DecodeBody(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var source = r.ReadUInt16();
        var client = r.ReadUInt16();
        var from = r.ReadUInt16();
        var type = r.ReadByte();
        var argument = r.ReadByte();
        r.ReadUInt16();
        var ticket = r.ReadUInt32();
        var character = MasterCharacterRecord.Decode(r.ReadBytes(MasterCharacterRecord.Size));
        var worn = ReadRows(ref r, true);
        var bag = ReadRows(ref r, false);
        var skillCount = r.ReadUInt16();
        if (skillCount > MaxSkillRows)
        {
            throw new InvalidPacketException($"{skillCount} skill rows exceed the {MaxSkillRows} the game accepts.");
        }
        var skills = new List<ZoneSkillRow>(skillCount);
        for (var i = 0; i < skillCount; i++)
        {
            var id = r.ReadUInt16();
            var level = r.ReadByte();
            r.ReadUInt16();
            skills.Add(new ZoneSkillRow(id, level));
        }
        return new PrepareEnteringZone
        {
            SourceServerIndex = source,
            ClientIndex = client,
            FromZone = from,
            ChangeType = type,
            ChangeArgument = argument,
            Ticket = ticket,
            Character = character,
            WornItems = worn,
            BagItems = bag,
            Skills = skills,
            Carried = r.ReadBytes(r.Remaining),
        };
    }

    private static List<ZoneItemRow> ReadRows(ref PacketReader r, bool worn)
    {
        var count = r.ReadUInt16();
        if (count > MaxItemRows)
        {
            throw new InvalidPacketException($"{count} item rows exceed the {MaxItemRows} the game accepts.");
        }
        var rows = new List<ZoneItemRow>(count);
        for (var i = 0; i < count; i++) rows.Add(ZoneItemRow.ReadFrom(ref r, worn));
        return rows;
    }
}

public sealed record PrepareEnteringZoneAck
{
    public required ushort SourceServerIndex { get; init; }
    public required ushort ClientIndex { get; init; }
    public required ulong CharUid { get; init; }
    public required uint Ticket { get; init; }
    public required ushort ToZone { get; init; }
    public required short StartX { get; init; }
    public required short StartY { get; init; }
    public required byte ChangeType { get; init; }

    public byte[] EncodeBody()
    {
        var w = new PacketWriter(23);
        w.WriteUInt16(SourceServerIndex);
        w.WriteUInt16(ClientIndex);
        w.WriteUInt64(CharUid);
        w.WriteUInt32(Ticket);
        w.WriteUInt16(ToZone);
        w.WriteInt16(StartX);
        w.WriteInt16(StartY);
        w.WriteByte(ChangeType);
        return w.ToArray();
    }

    public static PrepareEnteringZoneAck DecodeBody(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        return new PrepareEnteringZoneAck
        {
            SourceServerIndex = r.ReadUInt16(),
            ClientIndex = r.ReadUInt16(),
            CharUid = r.ReadUInt64(),
            Ticket = r.ReadUInt32(),
            ToZone = r.ReadUInt16(),
            StartX = r.ReadInt16(),
            StartY = r.ReadInt16(),
            ChangeType = r.ReadByte(),
        };
    }
}

public sealed record PrepareEnteringZoneCancel(ushort SourceServerIndex, ushort ClientIndex, ulong CharUid)
{
    public byte[] EncodeBody()
    {
        var w = new PacketWriter(12);
        w.WriteUInt16(SourceServerIndex);
        w.WriteUInt16(ClientIndex);
        w.WriteUInt64(CharUid);
        return w.ToArray();
    }

    public static PrepareEnteringZoneCancel DecodeBody(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        return new PrepareEnteringZoneCancel(r.ReadUInt16(), r.ReadUInt16(), r.ReadUInt64());
    }
}

public sealed record EnterZoneDone
{
    public required ushort ClientIndex { get; init; }
    public required ulong CharUid { get; init; }
    public required ushort ZoneId { get; init; }
    public required short StartX { get; init; }
    public required short StartY { get; init; }
    public byte Flag { get; init; }

    public byte[] EncodeBody()
    {
        var w = new PacketWriter(17);
        w.WriteUInt16(ClientIndex);
        w.WriteUInt64(CharUid);
        w.WriteUInt16(ZoneId);
        w.WriteInt16(StartX);
        w.WriteInt16(StartY);
        w.WriteByte(Flag);
        return w.ToArray();
    }

    public static EnterZoneDone DecodeBody(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        return new EnterZoneDone
        {
            ClientIndex = r.ReadUInt16(),
            CharUid = r.ReadUInt64(),
            ZoneId = r.ReadUInt16(),
            StartX = r.ReadInt16(),
            StartY = r.ReadInt16(),
            Flag = r.ReadByte(),
        };
    }
}

public sealed record EnterZoneAckOk(ushort ClientIndex, ulong CharUid, byte Flag)
{
    public byte[] EncodeBody()
    {
        var w = new PacketWriter(11);
        w.WriteUInt16(ClientIndex);
        w.WriteUInt64(CharUid);
        w.WriteByte(Flag);
        return w.ToArray();
    }

    public static EnterZoneAckOk DecodeBody(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        return new EnterZoneAckOk(r.ReadUInt16(), r.ReadUInt64(), r.ReadByte());
    }
}
