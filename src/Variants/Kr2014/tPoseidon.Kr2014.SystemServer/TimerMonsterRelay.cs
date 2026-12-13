using tPoseidon.Core.Net.Trident;

namespace tPoseidon.Kr2014.SystemServer;

public sealed class TimerMonsterRelay
{
    private readonly Func<IReadOnlyCollection<SocialMember>> _members;
    private readonly Action<string> _log;

    public TimerMonsterRelay(Func<IReadOnlyCollection<SocialMember>> members, Action<string> log)
    {
        _members = members ?? throw new ArgumentNullException(nameof(members));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<int> BroadcastAsync(ReadOnlyMemory<byte> body, CancellationToken ct)
    {
        var frame = body.ToArray();
        var sent = 0;
        foreach (var member in _members())
        {
            try
            {
                await member.Context.SendFrameAsync(tPoseidon.Core.Net.World.TimerMonsterFrames.Notice, frame, (byte)Random.Shared.Next(1, 256), ct).ConfigureAwait(false);
                sent++;
            }
            catch (Exception ex) when (ex is ObjectDisposedException or IOException or System.Net.Sockets.SocketException)
            {
                _log($"[timer-monster] not delivered to 0x{member.Character.CharacterId:X}: {ex.Message}");
            }
        }
        return sent;
    }
}
