using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Guild;
using tPoseidon.Core.Net.Social;
using tPoseidon.Core.Net.Trident;

namespace tPoseidon.Kr2014.SystemServer;

public sealed class GuildBonusPush
{
    private readonly IGuildStore _guilds;
    private readonly GameServerLinks _games;
    private readonly System.Text.Encoding _text;
    private readonly Action<string> _log;

    public GuildBonusPush(IGuildStore guilds, GameServerLinks games, System.Text.Encoding text, Action<string> log)
    {
        _guilds = guilds ?? throw new ArgumentNullException(nameof(guilds));
        _games = games ?? throw new ArgumentNullException(nameof(games));
        _text = text ?? throw new ArgumentNullException(nameof(text));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public IReadOnlyList<GuildBonusEntry> Entries() =>
        GuildWeeklyRanking.AllGuilds(_guilds)
            .Where(GuildRankBonus.HoldsBonusRank)
            .OrderBy(guild => guild.GuildRanking)
            .ThenBy(guild => guild.GuildCode)
            .Select(guild => new GuildBonusEntry((uint)guild.GuildRanking, guild.GuildName))
            .ToArray();

    private byte[]? BodyOrNull()
    {
        try
        {
            return GuildBonusListFrames.Encode(Entries(), _text);
        }
        catch (Npgsql.NpgsqlException ex)
        {
            _log($"[guild] bonus guild list not read: {ex.Message}");
            return null;
        }
    }

    public async Task SendToAllAsync(CancellationToken ct)
    {
        var body = BodyOrNull();
        if (body is null) return;
        _log("[guild] bonus guild list sent to all game servers");
        await _games.BroadcastAsync(GuildBonusListFrames.Message, body, ct).ConfigureAwait(false);
    }

    public async Task SendToLinkAsync(TridentSessionContext link, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(link);
        var body = BodyOrNull();
        if (body is null) return;
        _log("[guild] bonus guild list sent to a game server");
        await _games.SendToLinkAsync(link, GuildBonusListFrames.Message, body, ct).ConfigureAwait(false);
    }
}
