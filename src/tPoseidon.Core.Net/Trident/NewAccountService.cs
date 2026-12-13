using System.Buffers.Binary;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;

namespace tPoseidon.Core.Net.Trident;

public sealed record NewAccountReply(ushort Opcode, byte[] Payload);

public sealed class NewAccountService
{
    public const ushort Request = 0x07D3;
    public const ushort Refused = 0x07D4;
    public const ushort Created = 0x07D5;
    public const uint PasswordMissing = 0x3ED;
    public const uint SendFailure = 0x3F6;
    public const uint Cancelled = 4;
    public const int MaxIdChars = 19;
    public const string OpenVariable = "TPOSEIDON_OPEN_REGISTRATION";

    private readonly IAccountStore _accounts;
    private readonly bool _open;

    public NewAccountService(IAccountStore accounts, bool open)
    {
        _accounts = accounts ?? throw new ArgumentNullException(nameof(accounts));
        _open = open;
    }

    public static bool OpenFromEnvironment(string? value) =>
        value is not null && (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase));

    public NewAccountReply Handle(ReadOnlySpan<byte> payload)
    {
        if (!TryReadText(ref payload, out var id) || !TryReadText(ref payload, out var password))
        {
            return Reply(Refused, PasswordMissing);
        }
        id = id.Trim(' ', '\t', '\n', '\r');
        if (id.Length > MaxIdChars)
        {
            id = id[..MaxIdChars];
        }
        if (!_open || id.Length == 0 || password.Length == 0 || _accounts.GetAccountByUsername(id) is not null)
        {
            return Reply(Refused, Cancelled);
        }
        try
        {
            _accounts.RegisterAccount(id, PasswordHasher.Hash(password));
        }
        catch (InvalidOperationException)
        {
            return Reply(Refused, Cancelled);
        }
        return new NewAccountReply(Created, []);
    }

    private static NewAccountReply Reply(ushort opcode, uint code)
    {
        var body = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(body, code);
        return new NewAccountReply(opcode, body);
    }

    private static bool TryReadText(ref ReadOnlySpan<byte> rest, out string text)
    {
        var end = rest.IndexOf((byte)0);
        if (end < 0)
        {
            text = string.Empty;
            return false;
        }
        text = ClientText.Encoding.GetString(rest[..end]);
        rest = rest[(end + 1)..];
        return true;
    }
}
