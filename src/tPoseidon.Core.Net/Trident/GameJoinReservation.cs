using System.Buffers.Binary;
using System.Security.Cryptography;
using tPoseidon.Core.Data;

namespace tPoseidon.Core.Net.Trident;

public readonly record struct GameJoinRequest(ulong CharacterUid, ushort Index, uint Crc)
{
    public const int PayloadBytes = sizeof(ulong) + sizeof(ushort) + sizeof(uint);

    public static bool TryParse(ReadOnlySpan<byte> payload, out GameJoinRequest request)
    {
        if (payload.Length < PayloadBytes)
        {
            request = default;
            return false;
        }

        request = new GameJoinRequest(
            BinaryPrimitives.ReadUInt64LittleEndian(payload),
            BinaryPrimitives.ReadUInt16LittleEndian(payload[sizeof(ulong)..]),
            BinaryPrimitives.ReadUInt32LittleEndian(payload[(sizeof(ulong) + sizeof(ushort))..]));
        return true;
    }
}

public enum GameJoinCheck
{
    Accepted,
    UnknownCharacter,
    ReservationMismatch,
}

public static class GameJoinReservation
{
    public static (ushort Index, uint Crc) Issue()
    {
        Span<byte> bytes = stackalloc byte[sizeof(ushort) + sizeof(uint)];
        RandomNumberGenerator.Fill(bytes);
        var crc = BinaryPrimitives.ReadUInt32LittleEndian(bytes[sizeof(ushort)..]);
        return (BinaryPrimitives.ReadUInt16LittleEndian(bytes), crc == 0 ? 1u : crc);
    }

    public static bool Matches(PendingGameJoin pending, GameJoinRequest request) =>
        pending.SelectedCharacterId == request.CharacterUid
        && pending.LoginIndex == request.Index
        && pending.LoginCrc == request.Crc;

    public static GameJoinCheck Check(IAccountStore store, GameJoinRequest request, TimeSpan window, out PendingGameJoin? pending)
    {
        ArgumentNullException.ThrowIfNull(store);
        pending = store.FindPendingGameJoin(request.CharacterUid, window);
        if (pending is null) return GameJoinCheck.UnknownCharacter;
        if (Matches(pending, request)) return GameJoinCheck.Accepted;
        pending = null;
        return GameJoinCheck.ReservationMismatch;
    }
}
