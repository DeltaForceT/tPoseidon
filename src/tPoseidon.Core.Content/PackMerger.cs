using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public sealed record ResolvedTable(PackTable Source, ContentTableInfo Info, bool IsNew, IReadOnlyList<IReadOnlyList<string>> Values)
{
    public IReadOnlyList<IReadOnlyDictionary<string, string>> Overrides { get; init; } = [];

    public IReadOnlySet<string> Removals { get; init; } = new HashSet<string>();
}

public static class PackMerger
{
    public static byte[] Merge(byte[] xml, IReadOnlyList<ResolvedTable> tables)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(tables);
        foreach (var table in tables.Where(table => table.Values.Count > 0 || table.IsNew || table.Overrides.Count > 0 || table.Removals.Count > 0))
        {
            var names = table.Info.Fields.Select(field => field.Name).ToList();
            if (table.IsNew)
            {
                var definition = new LibConfigTableDefinition(
                    table.Info.Name,
                    "content-pack",
                    table.Info.InfoId,
                    table.Info.Fields.Select(field => new LibConfigFieldDefinition(field.Name, field.IsKey, field.DataType)).ToList(),
                    table.Values);
                xml = LibConfigXmlTableAdder.AddMissingTables(xml, [definition]).Xml;
            }
            else
            {
                var key = table.Info.KeyFields[0].Name;
                foreach (var change in table.Overrides)
                {
                    xml = LibConfigXmlRowEditor.SetFields(xml, new LibConfigFieldPatch(table.Info.Name, key, change[key].Trim(), change.Where(pair => !string.Equals(pair.Key, key, StringComparison.Ordinal)).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)));
                }

                if (table.Removals.Count > 0) xml = LibConfigXmlRowEditor.RemoveRows(xml, table.Info.Name, key, table.Removals);
                xml = LibConfigXmlRowEditor.AddMissingRows(xml, new LibConfigRowPatch(table.Info.Name, key, names, table.Values) { SecondKeyField = ContentRowKeys.SecondColumn(table.Info) }).Xml;
            }
        }

        return xml;
    }
}
