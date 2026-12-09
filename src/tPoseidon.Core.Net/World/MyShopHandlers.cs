using System.Data.Common;
using System.Text;
using tPoseidon.Core.Common;

namespace tPoseidon.Core.Net.World;

public readonly record struct MyShopReturn(ushort Zone, ushort X, ushort Y);

public static class MyShopHandlers
{
    public static void Register(
        OpcodeDispatcher dispatcher,
        Func<Opcode, byte[], CancellationToken, Task> send,
        Func<bool> canEnter,
        Func<MyShopReturn?> locate,
        Func<Task> depart,
        Func<Task> restore,
        Func<Task> listCampItems,
        Func<bool> inShop,
        Func<ushort> entityId,
        Func<byte, IReadOnlyList<MyShopBought>> bought,
        Encoding text,
        Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(send);
        ArgumentNullException.ThrowIfNull(canEnter);
        ArgumentNullException.ThrowIfNull(locate);
        ArgumentNullException.ThrowIfNull(depart);
        ArgumentNullException.ThrowIfNull(restore);
        ArgumentNullException.ThrowIfNull(listCampItems);
        ArgumentNullException.ThrowIfNull(inShop);
        ArgumentNullException.ThrowIfNull(entityId);
        ArgumentNullException.ThrowIfNull(bought);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(log);

        var closing = false;
        dispatcher.Register(Opcode.C2S_MYSHOP_OPEN, async (_, _, ct) =>
        {
            if (!canEnter())
            {
                log("[myshop] open request refused; answering 0x01AE");
                await send(Opcode.S2C_MYSHOP_REFUSED, Array.Empty<byte>(), ct).ConfigureAwait(false);
                return;
            }
            log("[myshop] open request; answering 0x01AD");
            closing = false;
            await depart().ConfigureAwait(false);
            await send(Opcode.S2C_MYSHOP_OPENED, Array.Empty<byte>(), ct).ConfigureAwait(false);
        });
        var inPurchaseStorage = false;
        dispatcher.Register(Opcode.C2S_PURCHASE_STORAGE_MODE, (_, _, _) =>
        {
            inPurchaseStorage = true;
            log("[myshop] purchase storage mode");
            return Task.CompletedTask;
        });
        dispatcher.Register(Opcode.C2S_PURCHASE_STORAGE_LEAVE, (_, _, _) =>
        {
            if (!inPurchaseStorage) return Task.CompletedTask;
            inPurchaseStorage = false;
            log("[myshop] purchase storage mode left");
            return Task.CompletedTask;
        });
        async Task AnswerBoughtAsync(byte category, Opcode list, Opcode cancelled, CancellationToken ct)
        {
            IReadOnlyList<MyShopBought> rows;
            try
            {
                rows = bought(category);
            }
            catch (DbException ex)
            {
                log($"[myshop] bought list {category} failed: {ex.Message}");
                await send(cancelled, Array.Empty<byte>(), ct).ConfigureAwait(false);
                return;
            }

            await send(list, MyShopFrames.BoughtList(rows, text), ct).ConfigureAwait(false);
        }

        dispatcher.Register(Opcode.C2S_BOUGHT_LIST, (_, _, ct) =>
            AnswerBoughtAsync(0, Opcode.S2C_BOUGHT_LIST, (Opcode)CampPurchaseFrames.BoughtListCancelled, ct));
        dispatcher.Register(Opcode.C2S_BOUGHT_LIST_CAMP, (_, _, ct) =>
            AnswerBoughtAsync(1, Opcode.S2C_BOUGHT_LIST_CAMP, (Opcode)CampPurchaseFrames.BoughtListCampCancelled, ct));
        dispatcher.Register(Opcode.C2S_MYSHOP_ENTER, async (_, _, ct) =>
        {
            if (!inShop() || closing)
            {
                log("[myshop] enter refused outside the purchase shop; answering 0x01B1");
                await send(Opcode.S2C_MYSHOP_ENTER_FAILED, Array.Empty<byte>(), ct).ConfigureAwait(false);
                return;
            }
            await listCampItems().ConfigureAwait(false);
        });
        dispatcher.Register(Opcode.C2S_MYSHOP_CLOSE, async (_, _, ct) =>
        {
            if (!inShop() || closing || locate() is not { } back) return;
            closing = true;
            log($"[myshop] close; back to map {back.Zone} ({back.X},{back.Y})");
            await depart().ConfigureAwait(false);
            await send(Opcode.S2C_MYSHOP_LEAVE, MyShopFrames.Leave(back.Zone, back.X, back.Y), ct).ConfigureAwait(false);
        });
        dispatcher.Register(Opcode.C2S_MYSHOP_LEFT, async (_, payload, ct) =>
        {
            if (payload.Length < sizeof(ushort) || System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(payload.Span) != entityId() || !inShop()) return;
            closing = false;
            await send(Opcode.S2C_MYSHOP_LEFT, Array.Empty<byte>(), ct).ConfigureAwait(false);
            await restore().ConfigureAwait(false);
        });
    }
}
