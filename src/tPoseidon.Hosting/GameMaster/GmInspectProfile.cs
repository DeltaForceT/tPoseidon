using Npgsql;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Hosting.Database;

namespace tPoseidon.Hosting.GameMaster;

public sealed record InspectSkill(int SkillId, int Level);

public sealed record InspectItem(ulong Uid, int ItemIndex, byte ItemClass, ushort Stack, byte Slot);

public sealed record InspectGuardian(byte SlotNum, short Type, string Name, short Level, int SkillPoint, bool Equipped, byte RareType, IReadOnlyList<GuardianSkill> Skills);

public interface IInspectProfileBook
{
    IReadOnlyList<InspectSkill>? Skills(string characterName);

    IReadOnlyList<InspectItem>? Worn(string characterName);

    IReadOnlyList<InspectItem>? Bag(string characterName);

    IReadOnlyList<InspectGuardian>? Guardians(string characterName);
}

public sealed class DatabaseInspectProfileBook : IInspectProfileBook
{
    private readonly DatabaseSettings _database;

    public DatabaseInspectProfileBook(DatabaseSettings database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
    }

    public IReadOnlyList<InspectSkill>? Skills(string characterName) => With<InspectSkill>(characterName, (source, id) =>
        new PostgresSkillStore(source).GetForCharacter(id).Select(skill => new InspectSkill(skill.SkillId, skill.SkillLevel)).OrderBy(skill => skill.SkillId).ToList());

    public IReadOnlyList<InspectItem>? Worn(string characterName) => Items(characterName, SlotKind.Equipment);

    public IReadOnlyList<InspectItem>? Bag(string characterName) => Items(characterName, SlotKind.Inventory);

    public IReadOnlyList<InspectGuardian>? Guardians(string characterName) => With<InspectGuardian>(characterName, (source, id) =>
    {
        var store = new PostgresGuardianStateStore(source);
        var found = new List<InspectGuardian>();
        foreach (var summary in store.LoadLogin(id).Guardians.OrderBy(guardian => guardian.SlotNum))
        {
            if (store.Load(id, summary.GuardianUid) is not { } state) continue;
            found.Add(new InspectGuardian(state.SlotNum, state.GuardianType, state.Name, state.Level, state.SkillPoint, summary.Equipped, state.RareType, state.Skills));
        }

        return (IReadOnlyList<InspectGuardian>)found;
    });

    private IReadOnlyList<InspectItem>? Items(string characterName, byte kind) => With<InspectItem>(characterName, (source, id) =>
        new PostgresItemStore(source).GetForCharacterBySlotKind(id, kind)
            .Select(item => new InspectItem(item.ItemUid, item.ItemIndex, item.ItemClass, item.Stack, item.SlotPosition))
            .OrderBy(item => item.Slot).ThenBy(item => item.Uid).ToList());

    private IReadOnlyList<T>? With<T>(string characterName, Func<NpgsqlDataSource, ulong, IReadOnlyList<T>> read)
    {
        ArgumentNullException.ThrowIfNull(characterName);
        try
        {
            using var source = NpgsqlDataSource.Create(_database.Connection);
            ActiveSchemaProvider.Set(_database.Schema);
            return new PostgresCharacterDirectory(source).FindCharacterId(characterName) is { } id ? read(source, id) : null;
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
        {
            throw DatabaseErrors.Explain(ex, new NpgsqlConnectionStringBuilder(_database.Connection));
        }
    }
}
