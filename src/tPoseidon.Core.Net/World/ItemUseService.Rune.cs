using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Guardian;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Net.World;

public sealed partial class ItemUseService
{
    private async Task UseSlotItemAsync(Item item, ItemParamEntry definition, ulong wireUid, CancellationToken ct)
    {
        if (_player.ExtendGuardianSlots is not { } extend)
        {
            await RefuseAsync($"guardian slot item {item.ItemIndex}: no guardian owner", ct).ConfigureAwait(false);
            return;
        }
        var outcome = await extend(item, ct).ConfigureAwait(false);
        switch (outcome.Status)
        {
            case SlotExtendStatus.Extended when outcome.ItemChange is { } change:
                await SendAsync(Opcode.S2C_ITEM_OPERATION, QuestResultFrames.ItemOperation(change), ct).ConfigureAwait(false);
                await SendAsync((Opcode)GuardianFrames.SlotMaxChanged, GuardianFrames.SlotMax(outcome.NewSlotMax), ct).ConfigureAwait(false);
                await AnswerAsync(definition, wireUid, ct).ConfigureAwait(false);
                Console.WriteLine($"{_logTag} {_remote()}   guardian slot item {item.ItemIndex}: guardian slots now {outcome.NewSlotMax}");
                break;
            case SlotExtendStatus.Cancelled:
                await SendAsync((Opcode)GuardianFrames.SlotExtendRefused, Array.Empty<byte>(), ct).ConfigureAwait(false);
                await RefuseAsync($"guardian slot item {item.ItemIndex}: the master server refused the extension", ct).ConfigureAwait(false);
                break;
            default:
                await RefuseAsync($"guardian slot item {item.ItemIndex}: another guardian operation pending", ct).ConfigureAwait(false);
                break;
        }
    }

    private async Task UseRuneAsync(Item item, ItemParamEntry definition, ulong wireUid, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        if (data.Length < sizeof(uint))
        {
            await RefuseAsync($"rune {item.ItemIndex}: the request carries no slot", ct).ConfigureAwait(false);
            return;
        }
        var slot = BitConverter.ToUInt32(data.Span);
        if (!GuardianRuneRules.SlotInRange(slot))
        {
            await RefuseAsync($"rune {item.ItemIndex}: slot {slot} is out of range", ct).ConfigureAwait(false);
            return;
        }
        if (_player.RuneInfo?.Invoke(item.ItemIndex) is not { } rune)
        {
            await RefuseAsync($"rune {item.ItemIndex}: no {GuardianTables.RuneSkillTable} row", ct).ConfigureAwait(false);
            return;
        }
        if (_player.EquipRune is not { } equip)
        {
            await RefuseAsync($"rune {item.ItemIndex}: no guardian to equip", ct).ConfigureAwait(false);
            return;
        }
        var outcome = await equip(new RuneEquipRequest(item, rune, (int)slot), ct).ConfigureAwait(false);
        switch (outcome.Status)
        {
            case RuneEquipStatus.Equipped when outcome.Rune is { } equipped:
                await SendAsync((Opcode)GuardianFrames.RuneEquipped, GuardianFrames.RuneEquippedWith(outcome.GuardianUid, equipped), ct).ConfigureAwait(false);
                await AnswerAsync(definition, wireUid, ct).ConfigureAwait(false);
                Console.WriteLine($"{_logTag} {_remote()}   rune {item.ItemIndex}: skill {equipped.SkillId} in slot {equipped.Slot} of guardian {outcome.GuardianUid}");
                break;
            case RuneEquipStatus.Cancelled:
                await SendAsync((Opcode)GuardianFrames.RuneRefused, Array.Empty<byte>(), ct).ConfigureAwait(false);
                Console.WriteLine($"{_logTag} {_remote()}   rune {item.ItemIndex}: the master server refused the equip");
                break;
            default:
                await RefuseAsync($"rune {item.ItemIndex}: no awakened guardian or another guardian operation pending", ct).ConfigureAwait(false);
                break;
        }
    }
}
