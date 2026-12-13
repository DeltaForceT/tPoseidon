using System.Text.Json;
using tPoseidon.Core.Common.Updates;

namespace tPoseidon.Tools.ReleasePack;

internal static class MergeCommand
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

        if (!options.TryGetValue("input", out var input) || !options.TryGetValue("output", out var output) || options.Keys.Any(name => name is not ("input" or "output" or "key")))
        {
            return Usage();
        }

        try
        {
            var written = Merge(input.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), output, options.GetValueOrDefault("key"));
            foreach (var path in written)
            {
                Console.WriteLine($"merged: {path}");
            }

            return 0;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException)
        {
            Console.Error.WriteLine("error: " + ex.Message);
            return 1;
        }
    }

    public static IReadOnlyList<string> Merge(IReadOnlyList<string> inputs, string output, string? keyFile)
    {
        if (inputs.Count == 0)
        {
            throw new InvalidDataException("There is no input folder to merge.");
        }

        Directory.CreateDirectory(output);
        var manifests = new List<JsonDocument>();
        try
        {
            foreach (var folder in inputs)
            {
                var manifest = Directory.EnumerateFiles(folder, "tposeidon-*-manifest.json").SingleOrDefault()
                    ?? throw new InvalidDataException($"{folder} has no single release manifest.");
                manifests.Add(JsonDocument.Parse(File.ReadAllBytes(manifest)));
                foreach (var file in Directory.EnumerateFiles(folder).Where(path => IsPart(Path.GetFileName(path))))
                {
                    File.Copy(file, Path.Combine(output, Path.GetFileName(file)), overwrite: true);
                }
            }

            var first = manifests[0].RootElement;
            foreach (var other in manifests.Skip(1))
            {
                foreach (var field in new[] { "schema", "version", "commit", "buildTag" })
                {
                    if (other.RootElement.GetProperty(field).GetString() != first.GetProperty(field).GetString())
                    {
                        throw new InvalidDataException($"The parts to merge disagree on {field}.");
                    }
                }
            }

            var version = first.GetProperty("version").GetString() ?? "";
            var manifestPath = Path.Combine(output, ReleaseManifest.FileName(ReleaseManifest.FilePrefix, version));
            using (var file = File.Create(manifestPath))
            using (var json = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true }))
            {
                json.WriteStartObject();
                foreach (var field in new[] { "schema", "product", "version", "commit", "buildTag", "builtAt" })
                {
                    json.WriteString(field, first.GetProperty(field).GetString());
                }

                json.WriteStartArray("packages");
                foreach (var package in manifests.SelectMany(manifest => manifest.RootElement.GetProperty("packages").EnumerateArray()).OrderBy(package => package.GetProperty("file").GetString(), StringComparer.Ordinal))
                {
                    package.WriteTo(json);
                }

                json.WriteEndArray();
                json.WriteEndObject();
                json.Flush();
                file.WriteByte((byte)'\n');
            }

            var written = new List<string> { manifestPath };
            if (keyFile is not null)
            {
                written.AddRange(ReleaseSigning.Sign(ReleaseSigning.SignableFilesIn(output), output, keyFile));
            }

            return written;
        }
        finally
        {
            foreach (var manifest in manifests)
            {
                manifest.Dispose();
            }
        }
    }

    private static bool IsPart(string name) =>
        name.StartsWith("tposeidon-", StringComparison.Ordinal)
        && !name.EndsWith("-manifest.json", StringComparison.Ordinal)
        && (name.EndsWith(".zip", StringComparison.Ordinal) || name.EndsWith(".tar.gz", StringComparison.Ordinal) || name.EndsWith(".exe", StringComparison.Ordinal) || name.EndsWith("-files.json", StringComparison.Ordinal));

    private static int Usage()
    {
        PackOptions.PrintUsage();
        return 2;
    }
}
