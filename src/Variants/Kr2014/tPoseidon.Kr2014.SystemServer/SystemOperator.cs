using System.Text;
using tPoseidon.Core.Net.World;

namespace tPoseidon.Kr2014.SystemServer;

public sealed class SystemOperator
{
    public const string InvalidCommand = "Invalid command.";

    private readonly Func<byte[], CancellationToken, Task> _sendToGameServers;
    private readonly Encoding _text;
    private readonly TextWriter _output;

    public SystemOperator(Func<byte[], CancellationToken, Task> sendToGameServers, Encoding text, TextWriter output)
    {
        _sendToGameServers = sendToGameServers ?? throw new ArgumentNullException(nameof(sendToGameServers));
        _text = text ?? throw new ArgumentNullException(nameof(text));
        _output = output ?? throw new ArgumentNullException(nameof(output));
    }

    public async Task RunAsync(TextReader input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        while (!ct.IsCancellationRequested && await input.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            await ExecuteAsync(line, ct).ConfigureAwait(false);
        }
    }

    public async Task<bool> ExecuteAsync(string line, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line.Trim().Length == 0) return false;
        if (!TimerMonsterFrames.TryOperatorCommand(line, _text, out var body))
        {
            await _output.WriteLineAsync(InvalidCommand).ConfigureAwait(false);
            return false;
        }
        await _sendToGameServers(body, ct).ConfigureAwait(false);
        return true;
    }
}
