using System.Text;
using tPoseidon.Core.Common;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.Net.Social;

public readonly record struct GuildBonusEntry(uint Rank, string GuildName);

public static class GuildBonusListFrames
{
    public const ushort Message = 0x2CBA;
    public const int MaxLength = 0x7F8;

    public static byte[] Encode(IReadOnlyList<GuildBonusEntry> entries, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(2 + entries.Count * 24);
        w.WriteUInt16((ushort)entries.Count);
        foreach (var entry in entries)
        {
            w.WriteUInt32(entry.Rank);
            w.WriteNulTerminated(entry.GuildName, text);
        }
        var body = w.ToArray();
        if (body.Length > MaxLength) throw new InvalidOperationException($"A guild bonus list is at most {MaxLength} bytes.");
        return body;
    }

    public static IReadOnlyList<GuildBonusEntry> Decode(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var reader = new PacketReader(payload);
        var count = reader.ReadUInt16();
        var entries = new List<GuildBonusEntry>(count);
        for (var i = 0; i < count; i++)
        {
            var rank = reader.ReadUInt32();
            entries.Add(new GuildBonusEntry(rank, reader.ReadNulTerminated(text)));
        }
        return entries;
    }
}

public sealed class GuildBonusBook
{
    private readonly Encoding _text;
    private readonly Action<string> _log;
    private volatile Dictionary<string, uint> _ranks = new();

    public GuildBonusBook(SystemServerLink link, Encoding text, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(link);
        _text = text ?? throw new ArgumentNullException(nameof(text));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        link.MessageReceived += ReceiveAsync;
    }

    public event Func<CancellationToken, Task>? Changed;

    public uint? RankOf(string? guildName) =>
        guildName is { Length: > 0 } && _ranks.TryGetValue(guildName, out var rank) ? rank : null;

    public Task ReceiveAsync(ushort opcode, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        if (opcode != GuildBonusListFrames.Message) return Task.CompletedTask;
        IReadOnlyList<GuildBonusEntry> entries;
        try
        {
            entries = GuildBonusListFrames.Decode(payload.Span, _text);
        }
        catch (InvalidPacketException ex)
        {
            _log($"[guild] bonus list dropped: {ex.Message}");
            return Task.CompletedTask;
        }
        var ranks = new Dictionary<string, uint>(entries.Count);
        foreach (var entry in entries) ranks[entry.GuildName] = entry.Rank;
        _ranks = ranks;
        foreach (var entry in entries) _log($"[guild] bonus guild rank {entry.Rank}: {entry.GuildName}");
        return Changed is { } changed ? changed(ct) : Task.CompletedTask;
    }
}
