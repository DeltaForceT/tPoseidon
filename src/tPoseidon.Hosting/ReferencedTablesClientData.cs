using tPoseidon.Core.LibConfig;

namespace tPoseidon.Hosting;

public static class ReferencedTablesClientData
{
    public const string Id = ReferencedTables.Id;
    public static string Title => Loc.T(HostStr.HostReferencedTablesClientDataTitle);

    public static ClientDataCheck Check(string libconfigPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libconfigPath);
        if (!File.Exists(libconfigPath))
        {
            return new ClientDataCheck(false, Loc.F(HostStr.HostClientFolderDoesNotExist, Path.GetFileName(libconfigPath)));
        }

        return Check(LibConfigDatDecryptor.DecryptFile(libconfigPath));
    }

    public static ClientDataCheck Check(byte[] xml)
    {
        var missing = LibConfigXmlTableAdder.MissingTables(xml, ReferencedTables.Tables);
        return missing.Count == 0
            ? new ClientDataCheck(false, Loc.T(HostStr.HostReferencedTablesClientDataTheTablesThatTheClient))
            : new ClientDataCheck(true, Loc.F(HostStr.HostReferencedTablesClientDataTheClientDataNamesTables, missing.Count));
    }

    public static ClientDataOutcome Apply(string libconfigPath, string? executablePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libconfigPath);
        var xml = LibConfigDatDecryptor.DecryptFile(libconfigPath);
        if (!Check(xml).Needed)
        {
            return new ClientDataOutcome(false, Loc.T(HostStr.HostReferencedTablesClientDataTheTablesThatTheClient));
        }

        ShadowSanctuaryClientData.RequireClientClosed(executablePath);
        var edit = LibConfigXmlTableAdder.AddMissingTables(xml, ReferencedTables.Tables);
        var encoded = LibConfigDatEncryptor.Encode(edit.Xml);
        var idxPath = ShadowSanctuaryClientData.IndexPath(libconfigPath);
        try
        {
            ShadowSanctuaryClientData.Backup(libconfigPath);
            ShadowSanctuaryClientData.Backup(idxPath);
            ShadowSanctuaryClientData.Replace(libconfigPath, encoded.Dat);
            ShadowSanctuaryClientData.Replace(idxPath, encoded.Idx);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new PlayFailure(PlayFailureReason.ClientNotWritable, Loc.F(HostStr.HostClientAddressPatchCouldNotUpdate, libconfigPath, ex.Message), Loc.T(HostStr.HostClientFolderMoveTheClientToA), ex);
        }
        catch (IOException ex)
        {
            throw new PlayFailure(PlayFailureReason.ClientRunning, Loc.F(HostStr.HostClientAddressPatchCouldNotUpdate, libconfigPath, ex.Message), Loc.T(HostStr.HostClientAddressPatchCloseTheGameClientThen), ex);
        }

        return new ClientDataOutcome(true, Loc.F(HostStr.HostReferencedTablesClientDataAddedTablesToTheOriginal, edit.Added, Path.GetFileName(libconfigPath), Path.GetFileName(libconfigPath), ClientAddressPatch.BackupSuffix));
    }
}
