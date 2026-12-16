using System.Buffers;
using System.Buffers.Binary;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Translator;

public sealed class LibConfigStreamEncoder
{
    private static readonly byte[] TablePrefix = "\t<TABLE name="u8.ToArray();

    private readonly Stream _output;
    private readonly uint[] _key;
    private readonly ArrayBufferWriter<byte> _index = new();
    private byte[] _plain = new byte[4096];
    private byte[] _cipher = new byte[4096];
    private long _padded;
    private bool _started;

    public LibConfigStreamEncoder(Stream output, string key = LibConfigDatDecryptor.DefaultKey)
    {
        ArgumentNullException.ThrowIfNull(output);
        _output = output;
        _key = LibConfigDatEncryptor.KeyWords(key);
    }

    public int Tables { get; private set; }

    public long PaddedLength => _padded;

    public void WriteLine(ReadOnlySpan<byte> line)
    {
        if (!_started)
        {
            _output.WriteByte(LibConfigDatEncryptor.FormatMarker);
            _started = true;
        }

        if (line.StartsWith(TablePrefix) && line.Length > TablePrefix.Length && LibConfigXmlStyle.IsQuote(line[TablePrefix.Length]))
        {
            var quote = line[TablePrefix.Length];
            var nameStart = TablePrefix.Length + 1;
            var nameLength = line[nameStart..].IndexOf(quote);
            _index.Write(line.Slice(nameStart, nameLength));
            _index.Write<byte>([0]);
            Span<byte> offset = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(offset, (uint)(_padded + 1));
            _index.Write(offset);
            Tables++;
        }

        var padding = LibConfigDatEncryptor.BlockBytes - line.Length % LibConfigDatEncryptor.BlockBytes;
        var total = line.Length + padding;
        if (_plain.Length < total)
        {
            var size = Math.Max(total, _plain.Length * 2);
            _plain = new byte[size];
            _cipher = new byte[size];
        }

        line.CopyTo(_plain);
        Array.Clear(_plain, line.Length, padding);
        for (var offset = 0; offset < total; offset += LibConfigDatEncryptor.BlockBytes)
        {
            LibConfigDatEncryptor.EncryptBlock(_plain.AsSpan(offset, LibConfigDatEncryptor.BlockBytes), _cipher.AsSpan(offset, LibConfigDatEncryptor.BlockBytes), _key);
        }

        _output.Write(_cipher, 0, total);
        _padded += total;
    }

    public byte[] Finish()
    {
        if (!_started)
        {
            _output.WriteByte(LibConfigDatEncryptor.FormatMarker);
            _started = true;
        }

        _output.Flush();
        return _index.WrittenSpan.ToArray();
    }
}
