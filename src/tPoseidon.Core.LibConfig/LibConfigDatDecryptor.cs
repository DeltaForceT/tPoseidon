using System.Buffers.Binary;
using System.Text;

namespace tPoseidon.Core.LibConfig;

public static class LibConfigDatDecryptor
{
    public const string DefaultKey = "#ShowMeTheMoney#";

    private const uint Delta = 0x9E3779B9;
    private const uint InitialSum = 0xC6EF3720;
    private const int Rounds = 32;

    public static byte[] DecryptFile(string datPath, string key = DefaultKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(datPath);
        var bytes = File.ReadAllBytes(datPath);
        return Decrypt(bytes, key);
    }

    public static byte[] Decrypt(ReadOnlySpan<byte> file, string key = DefaultKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (file.Length < 1)
        {
            throw new InvalidDataException("libconfig .dat is empty.");
        }

        if (LooksLikePlaintextXml(file))
        {
            var skipBom = file.Length >= 3 && file[0] == 0xEF && file[1] == 0xBB && file[2] == 0xBF;
            return (skipBom ? file[3..] : file).ToArray();
        }

        return DecryptBody(file[1..], key);
    }

    public static byte[] DecryptBody(ReadOnlySpan<byte> ciphertext, string key) => StripNulBytes(DecryptBlocks(ciphertext, key));

    public static byte[] DecryptBlocks(ReadOnlySpan<byte> ciphertext, string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        var keyBytes = Encoding.ASCII.GetBytes(key);
        if (keyBytes.Length != 16)
        {
            throw new ArgumentException(
                $"XTEA key must be exactly 16 ASCII bytes; got {keyBytes.Length} for '{key}'.",
                nameof(key));
        }

        var keyWords = new uint[4];
        for (var i = 0; i < 4; i++)
        {
            keyWords[i] = BinaryPrimitives.ReadUInt32BigEndian(keyBytes.AsSpan(i * 4, 4));
        }

        var bodyLen = ciphertext.Length;
        var paddedLen = (bodyLen + 7) & ~7;
        var input = new byte[paddedLen];
        ciphertext.CopyTo(input);

        var first = new uint[Rounds];
        var second = new uint[Rounds];
        var sum = InitialSum;
        for (var i = 0; i < Rounds; i++)
        {
            first[i] = unchecked(sum + keyWords[(sum >> 11) & 3]);
            sum = unchecked(sum - Delta);
            second[i] = unchecked(sum + keyWords[sum & 3]);
        }

        var output = new byte[paddedLen];
        var blocks = paddedLen / 8;
        const int Chunk = 1 << 16;
        var chunks = (blocks + Chunk - 1) / Chunk;
        if (chunks <= 1)
        {
            DecryptRange(input, output, 0, blocks, first, second);
        }
        else
        {
            Parallel.For(0, chunks, chunk => DecryptRange(input, output, chunk * Chunk, Math.Min(blocks, (chunk + 1) * Chunk), first, second));
        }

        return output;
    }

    private static bool LooksLikePlaintextXml(ReadOnlySpan<byte> file)
    {
        var s = file;
        if (s.Length >= 3 && s[0] == 0xEF && s[1] == 0xBB && s[2] == 0xBF)
        {
            s = s[3..];
        }
        ReadOnlySpan<byte> xmlDecl = "<?xml"u8;
        ReadOnlySpan<byte> openTag = "<"u8;
        return s.StartsWith(xmlDecl) || s.StartsWith(openTag);
    }

    private static byte[] StripNulBytes(byte[] input)
    {
        var write = 0;
        for (var read = 0; read < input.Length; read++)
        {
            if (input[read] == 0) continue;
            input[write++] = input[read];
        }
        if (write == input.Length) return input;
        var trimmed = new byte[write];
        Array.Copy(input, trimmed, write);
        return trimmed;
    }

    private static void DecryptRange(byte[] input, byte[] output, int fromBlock, int toBlock, uint[] first, uint[] second)
    {
        for (var block = fromBlock; block < toBlock; block++)
        {
            var offset = block * 8;
            var v0 = BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(offset, 4));
            var v1 = BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(offset + 4, 4));
            for (var i = 0; i < Rounds; i++)
            {
                v1 = unchecked(v1 - ((((v0 << 4) ^ (v0 >> 5)) + v0) ^ first[i]));
                v0 = unchecked(v0 - ((((v1 << 4) ^ (v1 >> 5)) + v1) ^ second[i]));
            }

            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(offset, 4), v0);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(offset + 4, 4), v1);
        }
    }
}
