using System.Buffers.Binary;
using System.Text;

namespace tPoseidon.Core.Net.Social;

public static class GuildMaintainFrames
{
    public const ushort ExecutiveListRequest = 0x2C34;
    public const ushort ExecutiveListResult = 0x2C35;
    public const ushort ChangeMasterRequest = 0x2C36;
    public const ushort ChangeMasterResult = 0x2C37;
    public const ushort ChangeMasterAsk = 0x2C38;
    public const ushort ChangeMasterCancel = 0x2C39;
    public const ushort ChangeMasterCancelled = 0x2C3A;
    public const ushort ChangeMasterAnswer = 0x2C3B;
    public const ushort ChangeMasterAnswered = 0x2C3C;
    public const ushort ChangeMasterDone = 0x2C3D;
    public const ushort RenameCheck = 0x2C49;
    public const ushort RenameCheckResult = 0x2C4A;
    public const ushort RenameRequest = 0x2C4B;
    public const ushort RenameResult = 0x2C4C;

    public const ushort OrderAskGelder = 0xF2;
    public const ushort OrderSetGelder = 0xF3;
    public const ushort ReportGelder = 0xF6;

    public const byte ExecutiveMissingGuild = 0;
    public const byte ExecutiveWrongPassword = 1;
    public const byte ExecutiveLowPoint = 2;
    public const byte ExecutiveCheckFailed = 3;

    public const byte MasterRequested = 0;
    public const byte MasterMissingGuild = 1;
    public const byte MasterTargetMissing = 2;
    public const byte MasterTargetOtherGuild = 3;
    public const byte MasterPositionRefused = 4;
    public const byte MasterNothingPending = 4;
    public const byte MasterCancelMissingGuild = 5;

    public const byte CancelledForTarget = 1;
    public const byte CancelledForRequester = 0;
    public const byte CancelledTargetLeft = 2;
    public const byte CancelledRequesterLeft = 3;

    public const byte AnswerDeclinedCode = 2;
    public const byte AnswerLowPointCode = 3;
    public const byte AnswerMissingGuildCode = 1;

    public const byte DoneOk = 0;
    public const byte DoneUnknown = 6;
    public const int DoneLength = 41;
    public const int DoneNameBytes = 20;

    public const ushort ChangeMasterZone = 0x58;
    public const int MinimumPoint = 50;
    public const int MinimumCost = 50;
    public const double CostRatio = 0.10000000149011612;

    public const byte RenameCheckOk = 0;
    public const byte RenameCheckMissingGuild = 1;
    public const byte RenameCheckWrongPassword = 2;
    public const byte RenameCheckTooYoung = 3;
    public const byte RenameCheckTooRecent = 4;

    public const byte RenameOk = 0;
    public const byte RenameMissingGuild = 1;
    public const byte RenameSameName = 2;
    public const byte RenameNoPermission = 3;
    public const byte RenameLowGelder = 4;
    public const byte RenameLowPoint = 5;
    public const byte RenameNameTaken = 6;
    public const byte RenameTooYoung = 7;
    public const byte RenameTooRecent = 8;
    public const byte RenameFailed = 9;

    public const int RenamePointCost = 500;
    public const int RenameGelderCost = 10_000_000;
    public const int RenameNameBytes = 24;

    public static byte[] Code(byte code) => new[] { code };

    public static byte[] Pair(byte first, byte second) => new[] { first, second };

    public static byte[] RenamedFor(string newName, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(newName);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(newName.Length + 2);
        w.WriteByte(RenameOk);
        w.WriteNulTerminated(newName, text);
        return w.ToArray();
    }

    public static byte[] AskFor(string requesterName, string guildName, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(requesterName);
        ArgumentNullException.ThrowIfNull(guildName);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(requesterName.Length + guildName.Length + 2);
        w.WriteNulTerminated(requesterName, text);
        w.WriteNulTerminated(guildName, text);
        return w.ToArray();
    }

    public static byte[] DoneFailed(byte code)
    {
        var body = new byte[DoneLength];
        body[0] = code;
        return body;
    }

    public static byte[] DoneFor(ulong previousMaster, ulong newMaster, string newMasterName, int pointChange, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(newMasterName);
        ArgumentNullException.ThrowIfNull(text);
        var body = new byte[DoneLength];
        body[0] = DoneOk;
        BinaryPrimitives.WriteUInt64LittleEndian(body.AsSpan(1), previousMaster);
        BinaryPrimitives.WriteUInt64LittleEndian(body.AsSpan(9), newMaster);
        var name = text.GetBytes(newMasterName);
        name.AsSpan(0, Math.Min(name.Length, DoneNameBytes - 1)).CopyTo(body.AsSpan(17));
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(37), pointChange);
        return body;
    }

    public static byte[] GelderOrder(uint gelder) => BitConverter.GetBytes(gelder);

    public static uint? ReadGelder(ReadOnlySpan<byte> data) =>
        data.Length < sizeof(uint) ? null : BinaryPrimitives.ReadUInt32LittleEndian(data);

    public static ulong? ReadTarget(ReadOnlySpan<byte> payload) =>
        payload.Length < sizeof(ulong) ? null : BinaryPrimitives.ReadUInt64LittleEndian(payload);

    public static byte? ReadAnswer(ReadOnlySpan<byte> payload) => payload.Length < 1 ? null : payload[0];

    public static int ChangeMasterCost(int guildPoint) =>
        Math.Max(MinimumCost, (int)Math.Ceiling((double)(float)(guildPoint * CostRatio)));
}
