using System.Collections.Concurrent;
using System.IO.Compression;
using System.Security.Cryptography;
using tPoseidon.Core.Common.Updates;

namespace tPoseidon.Tools.ReleasePack;

internal sealed record PlannedDelta(byte[] Content, PatchDelta Info);

internal static class PatchDeltas
{
    public const int MinFileBytes = 4096;
    public const int RequiredRatio = 2;

    public static IReadOnlyDictionary<string, PlannedDelta> Plan(PreviousRelease release, ReleaseDelta delta, PackageResult package, string packageTop, CancellationToken ct)
    {
        var planned = new ConcurrentDictionary<string, PlannedDelta>(StringComparer.Ordinal);
        if (release.Archive is null || package.Sources is null)
        {
            return planned;
        }

        var before = release.List.Files.ToDictionary(file => file.Path, StringComparer.Ordinal);
        var sources = package.Sources.ToDictionary(source => source.Entry, StringComparer.Ordinal);
        var candidates = delta.Changed
            .Where(file => file.Bytes >= MinFileBytes && file.Bytes <= FileDelta.MaxFileBytes
                && before.TryGetValue(file.Path, out var old) && old.Bytes >= MinFileBytes && old.Bytes <= FileDelta.MaxFileBytes
                && sources.TryGetValue(packageTop + "/" + file.Path, out var source) && source.SourcePath is not null)
            .ToList();
        var bases = ReleaseFiles.ReadFromArchive(release.Archive, candidates.Select(file => file.Path).ToHashSet(StringComparer.Ordinal));
        Parallel.ForEach(candidates, new ParallelOptions { CancellationToken = ct }, file =>
        {
            var old = before[file.Path];
            if (!bases.TryGetValue(file.Path, out var basis))
            {
                return;
            }

            if (!string.Equals(Convert.ToHexString(SHA256.HashData(basis)), old.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"{release.Archive} does not hold the {release.List.Version} version of {file.Path}.");
            }

            var target = File.ReadAllBytes(sources[packageTop + "/" + file.Path].SourcePath!);
            var content = FileDelta.Create(basis, target);
            if ((long)content.Length * RequiredRatio > Math.Min(file.Bytes, DeflatedSize(target)))
            {
                return;
            }

            var rebuilt = FileDelta.Apply(basis, content, target.Length);
            if (!rebuilt.AsSpan().SequenceEqual(target))
            {
                throw new InvalidDataException($"The delta of {file.Path} does not rebuild the file.");
            }

            planned[file.Path] = new PlannedDelta(content, new PatchDelta(file.Path, old.Sha256, old.Bytes, content.Length));
        });
        Console.WriteLine($"{release.List.Rid}: {planned.Count} of {delta.Changed.Count} changed files go into the {release.List.Version} patch as deltas");
        return planned;
    }

    private static long DeflatedSize(byte[] content)
    {
        using var counter = new CountingStream();
        using (var deflate = new DeflateStream(counter, CompressionLevel.Fastest, leaveOpen: true))
        {
            deflate.Write(content);
        }

        return counter.Length;
    }

    private sealed class CountingStream : Stream
    {
        private long _length;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => _length;

        public override long Position
        {
            get => _length;
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => _length += count;

        public override void Write(ReadOnlySpan<byte> buffer) => _length += buffer.Length;
    }
}
