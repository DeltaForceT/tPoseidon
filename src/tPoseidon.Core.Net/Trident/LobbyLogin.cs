using System.Buffers.Binary;
using System.Text;
using tPoseidon.Core.Data;

namespace tPoseidon.Core.Net.Trident;

public enum LobbyLoginRefusal : uint
{
    None = 0,
    IpBlocked = 60000,
    WrongIdOrPassword = 60003,
    SessionAlreadyLoggedIn = 60004,
    AccountBlocked = 60009,
    AccountWithdrawn = 60010,
    NoGameRow = 60011,
    GameBlocked = 60012,
    AlreadyLoggedIn = 60013,
    ClosedForPlayers = 60016,
}

public enum LobbyReserveRefusal : uint
{
    None = 0,
    NotLoggedIn = 0x4E77,
    UnknownWorld = 0xEA67,
    WorldClosed = 0xEA68,
    AlreadyReserved = 0xEA6E,
    IslandFull = 60015,
    StateChangeFailed = 60006,
}

public static class LobbyLogin
{
    public const ushort RefusalOpcode = 0x2CEF;
    public const ushort BlockNoticeOpcode = 0x2CF4;
    public const ushort ReserveRefusalOpcode = 0x2CF3;
    public const short BlockedAccess = 1;
    public const short WithdrawnAccess = 2;
    public const short BlockedGameAccess = 1;
    public const short ServerSelectedState = 3;
    public const int PenaltyNameBytes = 256;
    public const int BlockNoticeBytes = PenaltyNameBytes + 8 * sizeof(ushort);
    public static readonly TimeSpan StaleServerSelect = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan GameJoinWindow = TimeSpan.FromSeconds(30);
    public const short InGameState = 4;
    public const int FirstLoginServerNumber = 1;
    public const int GameCode = 1;
    public const char PlayerAuthority = 'A';
    public static readonly TimeSpan PenaltyReleasePeriod = TimeSpan.FromMinutes(1);

    public static LobbyLoginRefusal ForAccess(short accountAccess) => accountAccess switch
    {
        BlockedAccess => LobbyLoginRefusal.AccountBlocked,
        WithdrawnAccess => LobbyLoginRefusal.AccountWithdrawn,
        _ => LobbyLoginRefusal.None,
    };

    public static LobbyLoginRefusal Decide(LobbyAccountState? account, PenaltyNotice? runningPenalty, DateTimeOffset now, bool serverOpen = true)
    {
        if (account is null)
        {
            return LobbyLoginRefusal.NoGameRow;
        }
        var access = ForAccess(account.AccountAccess);
        if (access != LobbyLoginRefusal.None)
        {
            return access;
        }

        if (account.GameAccess == BlockedGameAccess && runningPenalty is not null)
        {
            return LobbyLoginRefusal.GameBlocked;
        }

        if (account.GameAccess != BlockedGameAccess && !serverOpen && account.Authority == PlayerAuthority)
        {
            return LobbyLoginRefusal.ClosedForPlayers;
        }

        if (account.State <= 0)
        {
            return LobbyLoginRefusal.None;
        }

        var staleServerSelect = account.State == ServerSelectedState
            && account.LatestLoginAt is { } loginAt
            && now - loginAt > StaleServerSelect;
        var abandonedGameJoin = account.State == InGameState
            && account.PendingJoinSince is { } handedOffAt
            && now - handedOffAt > GameJoinWindow;
        return staleServerSelect || abandonedGameJoin ? LobbyLoginRefusal.None : LobbyLoginRefusal.AlreadyLoggedIn;
    }

    public static LobbyReserveRefusal DecideReserve(bool loggedIn, short accountState, bool alreadyReserved, IReadOnlyList<LobbyWorldRow> worlds, ushort worldCode, ushort islandCode)
    {
        ArgumentNullException.ThrowIfNull(worlds);
        if (!loggedIn || accountState != 2)
        {
            return LobbyReserveRefusal.NotLoggedIn;
        }

        if (alreadyReserved)
        {
            return LobbyReserveRefusal.AlreadyReserved;
        }

        var row = worlds.FirstOrDefault(world => world.WorldCode == worldCode && world.IslandCode == islandCode);
        if (row is null)
        {
            return LobbyReserveRefusal.UnknownWorld;
        }

        if (!row.Active)
        {
            return LobbyReserveRefusal.WorldClosed;
        }

        return row.UserMax <= row.UserCur ? LobbyReserveRefusal.IslandFull : LobbyReserveRefusal.None;
    }

    public const int NoticeBytes = 0x413;
    public const int NoticeTextBytes = 0x400;
    public const int NoticeVisibleOffset = 0x402;
    public const int NoticeStampOffset = 0x403;

    public static byte[] NoticePayload(EventNotice? notice, TimeZoneInfo serverZone, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(serverZone);
        ArgumentNullException.ThrowIfNull(text);
        var payload = new byte[NoticeBytes];
        if (notice is null)
        {
            return payload;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(payload, notice.Version);
        var url = text.GetBytes(notice.Url);
        url.AsSpan(0, Math.Min(url.Length, NoticeTextBytes - 1)).CopyTo(payload.AsSpan(sizeof(ushort)));
        payload[NoticeVisibleOffset] = notice.Visible ? (byte)1 : (byte)0;
        var stamp = TimeZoneInfo.ConvertTime(notice.UpdatedAt, serverZone);
        var fields = new[] { (ushort)stamp.Year, (ushort)stamp.Month, (ushort)stamp.Day, (ushort)stamp.Hour, (ushort)stamp.Minute, (ushort)stamp.Second };
        for (var i = 0; i < fields.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(NoticeStampOffset + i * sizeof(ushort)), fields[i]);
        }

        return payload;
    }

    public static byte[] RefusalPayload(LobbyReserveRefusal refusal) => RefusalPayload((LobbyLoginRefusal)(uint)refusal);

    public static byte[] RefusalPayload(LobbyLoginRefusal refusal)
    {
        var payload = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)refusal);
        return payload;
    }

    public static byte[] BlockNoticePayload(PenaltyNotice penalty, TimeZoneInfo serverZone, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(penalty);
        ArgumentNullException.ThrowIfNull(serverZone);
        ArgumentNullException.ThrowIfNull(text);
        var payload = new byte[BlockNoticeBytes];
        var name = text.GetBytes(penalty.Name);
        name.AsSpan(0, Math.Min(name.Length, PenaltyNameBytes - 1)).CopyTo(payload);
        var release = TimeZoneInfo.ConvertTime(penalty.ReleaseAt, serverZone);
        var fields = new[]
        {
            (ushort)release.Year,
            (ushort)release.Month,
            (ushort)0,
            (ushort)release.Day,
            (ushort)release.Hour,
            (ushort)release.Minute,
            (ushort)release.Second,
            (ushort)0,
        };
        for (var i = 0; i < fields.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(PenaltyNameBytes + i * sizeof(ushort)), fields[i]);
        }

        return payload;
    }
}
