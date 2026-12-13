namespace tPoseidon.Hosting.ClientScan;

public sealed class AddressPatchFix : IClientFix
{
    public const string FixId = "address-patch";

    public string Id => FixId;

    public string Title => Loc.T(HostStr.HostAddressPatchFixPointTheClientAtThis);

    public bool CanRestore(ClientScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.ExecutablePath is { } executable && File.Exists(executable + ClientAddressPatch.BackupSuffix);
    }

    public FixOutcome Apply(ClientScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var executable = context.ExecutablePath ?? throw new HostingException(Loc.T(HostStr.HostAddressPatchFixThereIsNoClientProgram));
        if (context.ServerAddress is null || context.LobbyPort == 0)
        {
            throw new HostingException(Loc.T(HostStr.HostAddressPatchFixTheServerAddressIsNot));
        }

        var result = ClientAddressPatch.Apply(executable, context.ServerAddress, context.LobbyPort, context.ShopPort, context.StorageWeightLimit);
        return result.Changed
            ? new FixOutcome(true, Loc.F(HostStr.HostAddressPatchFixTheClientNowConnectsTo, result.Address, Path.GetFileName(executable), ClientAddressPatch.BackupSuffix))
            : new FixOutcome(false, Loc.F(HostStr.HostAddressPatchFixTheClientAlreadyConnectsTo, result.Address));
    }

    public FixOutcome Restore(ClientScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var executable = context.ExecutablePath ?? throw new HostingException(Loc.T(HostStr.HostAddressPatchFixThereIsNoClientProgram));
        var backup = executable + ClientAddressPatch.BackupSuffix;
        if (!File.Exists(backup))
        {
            return new FixOutcome(false, Loc.T(HostStr.HostAddressPatchFixThereIsNoSavedOriginal));
        }

        if (File.ReadAllBytes(backup).AsSpan().SequenceEqual(File.ReadAllBytes(executable)))
        {
            return new FixOutcome(false, Loc.T(HostStr.HostAddressPatchFixTheClientProgramIsAlready));
        }

        try
        {
            File.Copy(backup, executable, overwrite: true);
        }
        catch (IOException ex)
        {
            throw new PlayFailure(PlayFailureReason.ClientRunning, Loc.F(HostStr.HostAddressPatchFixCouldNotRestore, executable, ex.Message), Loc.T(HostStr.HostClientAddressPatchCloseTheGameClientThen), ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new PlayFailure(PlayFailureReason.ClientNotWritable, Loc.F(HostStr.HostAddressPatchFixCouldNotRestore, executable, ex.Message), Loc.T(HostStr.HostAddressPatchFixGiveYourAccountWriteAccess), ex);
        }

        return new FixOutcome(true, Loc.F(HostStr.HostAddressPatchFixIsTheOriginalAgain, Path.GetFileName(executable)));
    }
}
