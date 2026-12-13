using tPoseidon.Core.LibConfig;

namespace tPoseidon.Hosting;

public enum LibConfigRowKind
{
    Maps,
    Ids,
}

public sealed class LibConfigRowPatchData
{
    private readonly IReadOnlyList<LibConfigRowPatch> _patches;
    private readonly string _subject;
    private readonly LibConfigRowKind _rowKind;

    public LibConfigRowPatchData(IReadOnlyList<LibConfigRowPatch> patches, string subject, LibConfigRowKind rowKind = LibConfigRowKind.Maps)
    {
        ArgumentNullException.ThrowIfNull(patches);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        _patches = patches;
        _subject = subject;
        _rowKind = rowKind;
    }

    public static string RowKindText(LibConfigRowKind kind) => Loc.T(kind == LibConfigRowKind.Maps ? HostStr.HostRowKindMaps : HostStr.HostRowKindIds);

    public ClientDataCheck Check(string libconfigPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libconfigPath);
        if (!File.Exists(libconfigPath))
        {
            return new ClientDataCheck(false, Loc.F(HostStr.HostClientFolderDoesNotExist, Path.GetFileName(libconfigPath)));
        }

        return Check(LibConfigDatDecryptor.DecryptFile(libconfigPath));
    }

    public ClientDataCheck Check(byte[] xml)
    {
        var missing = _patches
            .Select(patch => (patch.Table, Keys: LibConfigXmlRowEditor.MissingKeys(xml, patch)))
            .Where(entry => entry.Keys.Count > 0)
            .ToList();
        return missing.Count == 0
            ? new ClientDataCheck(false, Loc.F(HostStr.HostLibConfigRowPatchDataTheAreAlreadyInThe, _subject))
            : new ClientDataCheck(true, Loc.F(_rowKind == LibConfigRowKind.Maps ? HostStr.HostLibConfigRowPatchDataTheClientDataHasNo : HostStr.HostLibConfigRowPatchDataTheClientDataHasNoFound, string.Join(Loc.T(HostStr.HostAndJoin), missing.Select(entry => Loc.F(HostStr.HostLibConfigRowPatchDataRowsFor, entry.Table, RowKindText(_rowKind), string.Join(", ", entry.Keys)))), _subject));
    }

    public ClientDataOutcome Apply(string libconfigPath, string? executablePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libconfigPath);
        var xml = LibConfigDatDecryptor.DecryptFile(libconfigPath);
        if (!Check(xml).Needed)
        {
            return new ClientDataOutcome(false, Loc.F(HostStr.HostLibConfigRowPatchDataTheAreAlreadyInThe, _subject));
        }

        ShadowSanctuaryClientData.RequireClientClosed(executablePath);
        var added = 0;
        foreach (var patch in _patches)
        {
            var edit = LibConfigXmlRowEditor.AddMissingRows(xml, patch);
            xml = edit.Xml;
            added += edit.Added;
        }

        var encoded = LibConfigDatEncryptor.Encode(xml);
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

        return new ClientDataOutcome(true, Loc.F(HostStr.HostLibConfigRowPatchDataAddedRowsToTheOriginal, added, Path.GetFileName(libconfigPath), Path.GetFileName(libconfigPath), ClientAddressPatch.BackupSuffix));
    }
}
