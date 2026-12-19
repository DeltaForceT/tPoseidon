using tPoseidon.Core.Data;

namespace tPoseidon.Core.Net.Social;

public sealed partial class GameMasterService
{
    public PlayerProfileDesk? Profiles { get; init; }

    public GameMasterOutbox? Profile(ulong gameMaster, IReadOnlyList<string> arguments, Func<string, ulong?> online)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(online);
        if (PlayerProfileDesk.Parse(arguments) is not { } command) return null;
        var outbox = new GameMasterOutbox();
        var label = $"profile {ProfileRules.Word(command.Op)} of '{command.Name}' by 0x{gameMaster:X}";
        if (Profiles is not { } desk) return ProfileRefused(outbox, gameMaster, label, ProfileError.NoMaster);
        if (desk.Character(command.Name) is not { } characterId) return ProfileRefused(outbox, gameMaster, label, ProfileError.NoCharacter);
        if (desk.Check(characterId, command) is { } refusal) return ProfileRefused(outbox, gameMaster, label, refusal);
        var isOnline = online(command.Name) is { } receiver && receiver == characterId;
        if (isOnline && command.Op == ProfileOp.SortCards) return ProfileRefused(outbox, gameMaster, label, ProfileError.NotHere);
        if (isOnline && PlayerProfileDesk.NeedsClient(command.Op))
        {
            outbox.Orders.Add(new PartyOrder(characterId, GameMasterProfileFrames.OrderProfile, 0, GameMasterProfileFrames.ProfileOrderFor(characterId, desk.OnlineRequest(command))));
            outbox.Notes.Add($"{label}: ordered to the game server ({Describe(command.Request)})");
            return outbox;
        }

        var result = desk.Run(characterId, command);
        if (!result.Ok) return ProfileRefused(outbox, gameMaster, label, result.Error);
        if (isOnline)
        {
            outbox.Orders.Add(new PartyOrder(characterId, GameMasterProfileFrames.OrderProfile, 0, GameMasterProfileFrames.ProfileOrderFor(characterId, command.Request)));
            outbox.Notes.Add($"{label}: saved through the Master, the game server refreshes the client ({Describe(command.Request)})");
            return outbox;
        }

        outbox.Messages.Add(new CoupleMessage(gameMaster, GameMasterProfileFrames.ProfileOk, GameMasterProfileFrames.ProfileDone(command.Op, false, result.Value, result.Count)));
        outbox.Notes.Add($"{label}: done through the Master ({Describe(command.Request)}, value {result.Value})");
        return outbox;
    }

    public static GameMasterOutbox? ProfileAnswer(ulong gameMaster, ReadOnlySpan<byte> order, uint result)
    {
        if (!GameMasterProfileFrames.TryReadProfileOrder(order, out var characterId, out var request)) return null;
        var outbox = new GameMasterOutbox();
        var label = $"profile {ProfileRules.Word(request.Op)} of 0x{characterId:X} by 0x{gameMaster:X}";
        var savedOnly = !PlayerProfileDesk.NeedsClient(request.Op);
        if (result == GameMasterFrames.AckOk || savedOnly)
        {
            var shown = result == GameMasterFrames.AckOk;
            outbox.Messages.Add(new CoupleMessage(gameMaster, GameMasterProfileFrames.ProfileOk, GameMasterProfileFrames.ProfileDone(request.Op, shown, GameMasterProfileFrames.ValueUnknown, request.Count)));
            outbox.Notes.Add($"{label}: {(shown ? "done on the game server" : $"saved, not shown now ({result})")} ({Describe(request)})");
            return outbox;
        }

        return ProfileRefused(outbox, gameMaster, label, Enum.IsDefined((ProfileError)result) ? (ProfileError)result : ProfileError.StoreFailed);
    }

    private static GameMasterOutbox ProfileRefused(GameMasterOutbox outbox, ulong gameMaster, string label, ProfileError error)
    {
        outbox.Messages.Add(new CoupleMessage(gameMaster, GameMasterProfileFrames.ProfileFail, new[] { (byte)error }));
        outbox.Notes.Add($"{label}: refused, {error}");
        return outbox;
    }

    private static string Describe(ProfileRequest request) =>
        $"uid 0x{request.Uid:X} id {request.Id} value {request.Value} extra {request.Extra} count {request.Count}";
}
