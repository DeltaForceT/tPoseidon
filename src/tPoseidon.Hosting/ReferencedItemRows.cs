using tPoseidon.Core.LibConfig;

namespace tPoseidon.Hosting;

public static class ReferencedItemRows
{
    public static LibConfigRowPatchData Data => new(ReferencedRows.Patches, Loc.T(HostStr.HostReferencedItemRowsRowsTheGameDataLeads), LibConfigRowKind.Ids);
}
