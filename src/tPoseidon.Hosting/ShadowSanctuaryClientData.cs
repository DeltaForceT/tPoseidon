using tPoseidon.Core.LibConfig;

namespace tPoseidon.Hosting;

public sealed record ClientDataCheck(bool Needed, string Reason);

public sealed record ClientDataOutcome(bool Changed, string Message);

public static class ShadowSanctuaryClientData
{
    public const string Id = "shadow-sanctuary-rows";
    public static string Title => Loc.T(HostStr.HostShadowSanctuaryClientDataAddTheShadowSanctuaryMap);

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
        var unlinked = ShadowSanctuaryRows.EclipseRows.Where(patch => LibConfigXmlRowEditor.FieldsDiffer(xml, patch)).ToList();
        var freed = ShadowSanctuaryRows.FreeEclipse(xml);
        var missing = ShadowSanctuaryRows.Patches
            .Select(patch => (patch.Table, Keys: LibConfigXmlRowEditor.MissingKeys(freed, patch)))
            .Where(entry => entry.Keys.Count > 0)
            .ToList();
        if (missing.Count == 0 && unlinked.Count == 0)
        {
            return new ClientDataCheck(false, Loc.T(HostStr.HostShadowSanctuaryClientDataTheShadowSanctuaryAndHarcon));
        }

        var reason = new List<string>();
        if (missing.Count > 0)
        {
            var parts = missing.Select(entry => Loc.F(HostStr.HostLibConfigRowPatchDataRowsFor, entry.Table, LibConfigRowPatchData.RowKindText(entry.Table is "MapInfoEx" or "MonsterScenario" ? LibConfigRowKind.Maps : LibConfigRowKind.Ids), string.Join(", ", entry.Keys)));
            reason.Add(Loc.F(HostStr.HostShadowSanctuaryClientDataTheClientDataHasNo, string.Join(Loc.T(HostStr.HostAndJoin), parts)));
        }

        if (unlinked.Count > 0)
        {
            reason.Add(Loc.F(HostStr.HostShadowSanctuaryClientDataEclipseStillCarriesAShadow, unlinked.Count));
        }

        return new ClientDataCheck(true, string.Join(" ", reason));
    }

    public static ClientDataOutcome Apply(string libconfigPath, string? executablePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libconfigPath);
        var xml = LibConfigDatDecryptor.DecryptFile(libconfigPath);
        if (!Check(xml).Needed)
        {
            return new ClientDataOutcome(false, Loc.T(HostStr.HostShadowSanctuaryClientDataTheShadowSanctuaryMapRows));
        }

        RequireClientClosed(executablePath);
        xml = ShadowSanctuaryRows.FreeEclipse(xml);
        var added = ShadowSanctuaryRows.Patches.Sum(patch => LibConfigXmlRowEditor.MissingKeys(xml, patch).Count);
        xml = ShadowSanctuaryRows.AddRows(xml);
        var encoded = LibConfigDatEncryptor.Encode(xml);
        var idxPath = IndexPath(libconfigPath);
        try
        {
            Backup(libconfigPath);
            Backup(idxPath);
            Replace(libconfigPath, encoded.Dat);
            Replace(idxPath, encoded.Idx);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new PlayFailure(PlayFailureReason.ClientNotWritable, Loc.F(HostStr.HostClientAddressPatchCouldNotUpdate, libconfigPath, ex.Message), Loc.T(HostStr.HostClientFolderMoveTheClientToA), ex);
        }
        catch (IOException ex)
        {
            throw new PlayFailure(PlayFailureReason.ClientRunning, Loc.F(HostStr.HostClientAddressPatchCouldNotUpdate, libconfigPath, ex.Message), Loc.T(HostStr.HostClientAddressPatchCloseTheGameClientThen), ex);
        }

        return new ClientDataOutcome(true, Loc.F(HostStr.HostShadowSanctuaryClientDataAddedRowsInTheOriginal, added, Path.GetFileName(libconfigPath), Path.GetFileName(libconfigPath), ClientAddressPatch.BackupSuffix));
    }

    public static bool CanRestore(string libconfigPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libconfigPath);
        return File.Exists(libconfigPath + ClientAddressPatch.BackupSuffix);
    }

    public static ClientDataOutcome Restore(string libconfigPath, string? executablePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libconfigPath);
        if (!CanRestore(libconfigPath))
        {
            return new ClientDataOutcome(false, Loc.F(HostStr.HostShadowSanctuaryClientDataThereIsNoSavedOriginal, Path.GetFileName(libconfigPath)));
        }

        RequireClientClosed(executablePath);
        var idxPath = IndexPath(libconfigPath);
        try
        {
            RestoreFile(libconfigPath);
            if (File.Exists(idxPath + ClientAddressPatch.BackupSuffix))
            {
                RestoreFile(idxPath);
            }
            else if (File.Exists(idxPath))
            {
                File.Delete(idxPath);
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new PlayFailure(PlayFailureReason.ClientNotWritable, Loc.F(HostStr.HostAddressPatchFixCouldNotRestore, libconfigPath, ex.Message), Loc.T(HostStr.HostAddressPatchFixGiveYourAccountWriteAccess), ex);
        }
        catch (IOException ex)
        {
            throw new PlayFailure(PlayFailureReason.ClientRunning, Loc.F(HostStr.HostAddressPatchFixCouldNotRestore, libconfigPath, ex.Message), Loc.T(HostStr.HostClientAddressPatchCloseTheGameClientThen), ex);
        }

        return new ClientDataOutcome(true, Loc.F(HostStr.HostShadowSanctuaryClientDataRestoredToTheOriginal, Path.GetFileName(libconfigPath)));
    }

    internal static string IndexPath(string libconfigPath) => Path.ChangeExtension(libconfigPath, ".idx");

    internal static void RequireClientClosed(string? executablePath)
    {
        if (executablePath is not null && RunningClient.IsRunning(executablePath))
        {
            throw new PlayFailure(PlayFailureReason.ClientRunning, Loc.F(HostStr.HostShadowSanctuaryClientDataIsRunningFromThisFolder, Path.GetFileName(executablePath)), Loc.T(HostStr.HostClientAddressPatchCloseTheGameClientThen), null);
        }
    }

    internal static void Backup(string path)
    {
        var backup = path + ClientAddressPatch.BackupSuffix;
        if (File.Exists(path) && !File.Exists(backup))
        {
            File.Copy(path, backup);
        }
    }

    internal static void Replace(string path, byte[] bytes)
    {
        var temporary = $"{path}.tposeidon-new";
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, path, overwrite: true);
    }

    private static void RestoreFile(string path)
    {
        File.Move(path + ClientAddressPatch.BackupSuffix, path, overwrite: true);
    }
}
