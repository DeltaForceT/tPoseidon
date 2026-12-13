using tPoseidon.Core.Common;
using tPoseidon.Core.Game.Items;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Net.World;

public sealed partial class ItemUseService
{
    private sealed record PendingUse(DateTimeOffset DueAt, Func<CancellationToken, Task> Complete);

    private PendingUse? _wait;

    public bool IsWaiting => Volatile.Read(ref _wait) is not null;

    public async Task TickWaitAsync(CancellationToken ct)
    {
        var wait = Volatile.Read(ref _wait);
        if (wait is null || Now() < wait.DueAt) return;
        if (Interlocked.CompareExchange(ref _wait, null, wait) != wait) return;
        if (_player.IsDead()) return;
        await wait.Complete(ct).ConfigureAwait(false);
    }

    public async Task CancelWaitAsync(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _wait, null) is null) return;
        await SendAsync((Opcode)ItemUseWaitRules.CancelledFrame, ItemUseFrames.WaitCancelled(_player.EntityId()), ct).ConfigureAwait(false);
    }

    public void DropWait() => Interlocked.Exchange(ref _wait, null);

    private DateTimeOffset Now() => _player.Clock?.Invoke() ?? DateTimeOffset.UtcNow;

    private async Task BeginWaitAsync(ItemParamEntry definition, Func<CancellationToken, Task> complete, CancellationToken ct)
    {
        var delay = TimeSpan.FromMilliseconds(ItemUseWaitRules.Milliseconds(definition.UseDelay));
        Volatile.Write(ref _wait, new PendingUse(Now() + delay, complete));
        await SendAsync((Opcode)ItemUseWaitRules.StartedFrame, ItemUseFrames.WaitStarted(_player.EntityId(), (ushort)definition.Id), ct).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} {_remote()}   item {definition.Id} waits {delay.TotalMilliseconds:0} ms before it is used");
    }
}
