using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.DataCatalog.Store;

public static class KrDataSupplement
{
    private const string NamePrefix = "shadow-sanctuary-rows-referenced-";
    private const string AbyssPrefix = "-abyss-";

    private const string WithoutShadowSanctuary = "-without-shadow-sanctuary";
    private const string WithoutRosemary = "-without-rosemary-exchange";

    public static CatalogSupplement Create() => Create(null, null);

    public static CatalogSupplement Create(AbyssDungeonSource? abyss, Action<string>? log) => Create(abyss, log, true, true);

    public static CatalogSupplement Create(AbyssDungeonSource? abyss, Action<string>? log, bool shadowSanctuary, bool rosemaryExchange)
    {
        var name = $"{NamePrefix}{ReferencedTables.Fingerprint}-{ReferencedRows.Fingerprint}-{RosemaryExchangeRows.Fingerprint}"
            + (shadowSanctuary ? string.Empty : WithoutShadowSanctuary)
            + (rosemaryExchange ? string.Empty : WithoutRosemary);
        byte[] Merge(byte[] xml)
        {
            xml = ReferencedRows.Merge(ReferencedTables.Merge(xml));
            if (shadowSanctuary) xml = ShadowSanctuaryRows.Merge(xml);
            return rosemaryExchange ? RosemaryExchangeRows.Merge(xml) : xml;
        }

        if (abyss is null)
        {
            return new CatalogSupplement(name, Merge);
        }

        return new CatalogSupplement(name + AbyssPrefix + abyss.Tag, xml => abyss.Merge(Merge(xml), log ?? (_ => { })));
    }
}
