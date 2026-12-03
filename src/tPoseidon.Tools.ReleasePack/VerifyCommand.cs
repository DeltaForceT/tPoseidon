using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using tPoseidon.Core.Common.Launcher;
using tPoseidon.Core.Common.Updates;

namespace tPoseidon.Tools.ReleasePack;

internal static partial class VerifyCommand
{
    public static int Run(IReadOnlyList<string> args)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 1; i < args.Count; i += 2)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Count)
            {
                return Usage();
            }

            options[args[i][2..]] = args[i + 1];
        }

        if (!options.TryGetValue("input", out var input) || !options.TryGetValue("key", out var key) || options.Keys.Any(name => name is not ("input" or "key" or "panel-source")))
        {
            return Usage();
        }

        try
        {
            var problems = Check(input, key, options.GetValueOrDefault("panel-source"));
            foreach (var problem in problems)
            {
                Console.Error.WriteLine("problem: " + problem);
            }

            Console.WriteLine(problems.Count == 0 ? "verify: OK" : $"verify: {problems.Count} problem(s)");
            return problems.Count == 0 ? 0 : 1;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine("error: " + ex.Message);
            return 1;
        }
    }

    public static IReadOnlyList<string> Check(string folder, string keyFile, string? panelSource)
    {
        var problems = new List<string>();
        var key = ReleaseSigning.ReadKey(keyFile);
        var sumsPath = Path.Combine(folder, ReleaseAssets.ChecksumFile);
        var signaturePath = Path.Combine(folder, ReleaseAssets.SignatureFile);
        if (!File.Exists(sumsPath) || !File.Exists(signaturePath))
        {
            problems.Add("SHA256SUMS or SHA256SUMS.sig is missing.");
            return problems;
        }

        var sums = File.ReadAllBytes(sumsPath);
        if (ManifestSignature.Verify(sums, File.ReadAllBytes(signaturePath), key.PublicKey) != SignatureVerdict.Valid)
        {
            problems.Add("the signature does not verify with the release key.");
        }

        if (panelSource is not null)
        {
            var match = PublicKeyPattern().Match(File.ReadAllText(panelSource));
            if (!match.Success || match.Groups["key"].Value != key.PublicKey)
            {
                problems.Add("the release key is not the public key built into the panel.");
            }
        }

        var listed = ReleaseChecksums.Parse(sums);
        foreach (var entry in listed)
        {
            var path = Path.Combine(folder, entry.FileName);
            if (!File.Exists(path))
            {
                problems.Add($"{entry.FileName} is listed but missing.");
            }
            else if (ReleaseChecksums.HashOf(path) != entry.Sha256)
            {
                problems.Add($"{entry.FileName} does not match its checksum.");
            }
        }

        foreach (var file in ReleaseSigning.SignableFilesIn(folder))
        {
            if (listed.All(entry => entry.FileName != Path.GetFileName(file)))
            {
                problems.Add($"{Path.GetFileName(file)} is not in the signed list.");
            }
        }

        foreach (var patch in Directory.EnumerateFiles(folder, "tposeidon-patch-*.zip").Order(StringComparer.Ordinal))
        {
            CheckPatch(folder, patch, problems);
        }

        return problems;
    }

    private static void CheckPatch(string folder, string patchPath, List<string> problems)
    {
        var name = Path.GetFileName(patchPath);
        if (!PatchNames.TryParsePatch(name, out var from, out var to, out var rid))
        {
            problems.Add($"{name} is not a patch name.");
            return;
        }

        var filesPath = Path.Combine(folder, PatchNames.Files(to, rid));
        if (!File.Exists(filesPath))
        {
            problems.Add($"{name} has no file list for {to} {rid}.");
            return;
        }

        var target = ReleaseFileList.Parse(File.ReadAllBytes(filesPath)).Files.ToDictionary(file => file.Path, StringComparer.Ordinal);
        using var zip = ZipFile.OpenRead(patchPath);
        var top = name[..^".zip".Length] + "/";
        var descriptionEntry = zip.GetEntry(top + PatchInfo.FileName);
        if (descriptionEntry is null)
        {
            problems.Add($"{name} has no {PatchInfo.FileName}.");
            return;
        }

        using var stream = descriptionEntry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var info = PatchInfo.Parse(buffer.ToArray());
        if (info.From != from || info.To != to || info.Rid != rid)
        {
            problems.Add($"{name} describes {info.From} to {info.To} for {info.Rid}.");
        }

        foreach (var removed in info.Removed.Where(target.ContainsKey))
        {
            problems.Add($"{name} removes {removed}, which the release still has.");
        }

        foreach (var changed in info.Changed)
        {
            if (!target.TryGetValue(changed.Path, out var expected) || expected.Sha256 != changed.Sha256)
            {
                problems.Add($"{name} carries {changed.Path} with a different hash than the file list.");
                continue;
            }

            var deltaInfo = info.DeltaList.FirstOrDefault(item => item.Path == changed.Path);
            if (deltaInfo is not null)
            {
                var deltaEntry = zip.GetEntry(top + PatchInfo.DeltaEntry(changed.Path));
                if (deltaEntry is null || deltaEntry.Length != deltaInfo.DeltaBytes)
                {
                    problems.Add($"{name} lacks the delta of {changed.Path}.");
                }

                continue;
            }

            var entry = zip.GetEntry(top + changed.Path);
            if (entry is null)
            {
                problems.Add($"{name} lacks {changed.Path}.");
                continue;
            }

            using var data = entry.Open();
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(data)), changed.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"{name} holds a damaged {changed.Path}.");
            }
        }
    }

    private static int Usage()
    {
        PackOptions.PrintUsage();
        return 2;
    }

    [GeneratedRegex(@"PublicKey\s*=\s*""(?<key>[^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex PublicKeyPattern();
}
