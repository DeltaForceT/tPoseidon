using tPoseidon.Core.Common;
using tPoseidon.Core.Common.Updates;
using tPoseidon.Tools.ReleasePack;

if (args.Length > 0 && args[0] is "make-key" or "sign")
{
    return SigningCommands.Run(args);
}

if (args.Length > 0 && args[0] == "merge")
{
    return MergeCommand.Run(args);
}

if (args.Length > 0 && args[0] == "verify")
{
    return VerifyCommand.Run(args);
}

var options = PackOptions.Parse(args);
if (options is null)
{
    PackOptions.PrintUsage();
    return 2;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};

try
{
    var releaseLock = ReleaseLock.Load();
    var builder = new PackageBuilder(RepoRoot.Path, options, releaseLock);
    Console.WriteLine($"{ReleaseManifest.Product} {builder.Identity}");
    var packages = new List<PackageResult>();
    var extras = new List<string>();
    foreach (var rid in options.Rids)
    {
        var package = await builder.BuildAsync(rid, cancellation.Token).ConfigureAwait(false);
        packages.Add(package);
        Console.WriteLine($"{rid}: {package.Path}");
        Console.WriteLine($"{rid}: sha256 {package.Sha256}");

        var files = ReleaseFiles.FromPackage(options.Version, rid, package);
        var filesPath = Path.Combine(builder.Output, PatchNames.Files(options.Version, rid));
        File.WriteAllBytes(filesPath, ReleaseFileList.Write(files));
        extras.Add(filesPath);
        if (builder.BuildSetup(rid, package) is { } setup)
        {
            extras.Add(setup);
            Console.WriteLine($"{rid} setup: {setup} ({new FileInfo(setup).Length} bytes)");
        }

        foreach (var location in options.Previous)
        {
            foreach (var previous in ReleaseFiles.LoadPrevious(location, rid).Where(previous => previous.List.Version != options.Version))
            {
                var patchTimer = System.Diagnostics.Stopwatch.StartNew();
                var patch = await ReleaseFiles.BuildPatchAsync(package, builder.PackageName(rid), previous, files, builder.Output, cancellation.Token).ConfigureAwait(false);
                packages.Add(patch);
                Console.WriteLine($"{rid} patch from {previous.List.Version}: {patch.Path} ({patch.Bytes} bytes, {patchTimer.Elapsed.TotalSeconds:F0}s)");
            }
        }

        if (PackageBuilder.HasLauncher(rid))
        {
            var launcherTimer = System.Diagnostics.Stopwatch.StartNew();
            var launcher = await builder.BuildLauncherAsync(rid, cancellation.Token).ConfigureAwait(false);
            Console.WriteLine($"{rid} launcher package in {launcherTimer.Elapsed.TotalSeconds:F0}s");
            packages.Add(launcher);
            Console.WriteLine($"{rid} launcher: {launcher.Path}");
            Console.WriteLine($"{rid} launcher: sha256 {launcher.Sha256}");
        }
    }

    var manifestPath = Path.Combine(builder.Output, ReleaseManifest.FileName(ReleaseManifest.FilePrefix, options.Version));
    new ReleaseManifest(builder.Identity, packages).Write(manifestPath, DateTimeOffset.UtcNow);
    Console.WriteLine($"manifest: {manifestPath}");
    if (options.SignKey is { } keyFile)
    {
        var signable = packages.Select(package => package.Path).Concat(extras).Append(manifestPath).ToList();
        foreach (var written in ReleaseSigning.Sign(signable, builder.Output, keyFile))
        {
            Console.WriteLine($"signed: {written}");
        }
    }

    return 0;
}
catch (Exception ex) when (ex is InvalidDataException or IOException or HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine("error: " + ex.Message);
    return 1;
}
