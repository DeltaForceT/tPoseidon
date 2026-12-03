using ZstdSharp;
using ZstdSharp.Unsafe;

namespace tPoseidon.Core.Common.Updates;

public static class FileDelta
{
    public const int MaxFileBytes = 64 * 1024 * 1024;
    public const int CompressionLevel = 19;
    private const int MinWindowLog = 10;
    private const int MaxWindowLog = 30;
    private const int DecoderWindowLog = 31;

    public static byte[] Create(ReadOnlySpan<byte> basis, ReadOnlySpan<byte> target)
    {
        if (basis.Length > MaxFileBytes || target.Length > MaxFileBytes)
        {
            throw new InvalidDataException("The file is too large for a delta.");
        }

        using var compressor = new Compressor(CompressionLevel);
        compressor.SetParameter(ZSTD_cParameter.ZSTD_c_windowLog, WindowLog(basis.Length, target.Length));
        compressor.SetParameter(ZSTD_cParameter.ZSTD_c_enableLongDistanceMatching, 1);
        compressor.LoadDictionary(basis);
        return compressor.Wrap(target).ToArray();
    }

    public static byte[] Apply(ReadOnlySpan<byte> basis, ReadOnlySpan<byte> delta, long expectedBytes)
    {
        if (expectedBytes < 0 || expectedBytes > MaxFileBytes || basis.Length > MaxFileBytes)
        {
            throw new InvalidDataException("The delta describes a file that is too large.");
        }

        using var decompressor = new Decompressor();
        decompressor.SetParameter(ZSTD_dParameter.ZSTD_d_windowLogMax, DecoderWindowLog);
        decompressor.LoadDictionary(basis);
        var output = new byte[expectedBytes];
        int written;
        try
        {
            written = decompressor.Unwrap(delta, output);
        }
        catch (ZstdException ex)
        {
            throw new InvalidDataException("The delta is damaged: " + ex.Message, ex);
        }

        if (written != expectedBytes)
        {
            throw new InvalidDataException($"The delta produced {written} bytes, not {expectedBytes}.");
        }

        return output;
    }

    private static int WindowLog(int basisBytes, int targetBytes)
    {
        var total = (long)basisBytes + targetBytes;
        var log = MinWindowLog;
        while (log < MaxWindowLog && (1L << log) < total)
        {
            log++;
        }

        return log;
    }
}
