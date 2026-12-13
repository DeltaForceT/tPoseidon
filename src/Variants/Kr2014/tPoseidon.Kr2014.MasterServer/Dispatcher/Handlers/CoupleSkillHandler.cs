using tPoseidon.Core.Data;
using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public sealed class CoupleSkillHandler : IInterServerHandler
{
    public static readonly InterServerOpcode[] Requests = { InterServerOpcode.McmdInsertCoupleSkill };

    private readonly ICoupleRulesStore _couples;
    private readonly ICharStore _characters;

    public CoupleSkillHandler(ICoupleRulesStore couples, ICharStore characters)
    {
        _couples = couples ?? throw new ArgumentNullException(nameof(couples));
        _characters = characters ?? throw new ArgumentNullException(nameof(characters));
    }

    public async ValueTask HandleAsync(MasterServerSession session, InterServerFrame frame, MasterContext ctx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(ctx);
        var charUid = frame.Header.CharUid;
        var stored = false;
        try
        {
            var insert = CoupleSkillMessages.Decode(frame.Body);
            if (_characters.GetCharacterById(charUid) is null)
            {
                ctx.Log($"InsertCoupleSkill: character 0x{charUid:X16} not found");
            }
            else
            {
                stored = _couples.InsertCoupleSkill(insert.CoupleCode, charUid, insert.Female, insert.SkillId, DateTimeOffset.UtcNow);
                ctx.Log($"InsertCoupleSkill char 0x{charUid:X16} couple {insert.CoupleCode} skill {insert.SkillId}: {(stored ? "stored" : "refused")}");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log($"InsertCoupleSkill char 0x{charUid:X16}: store threw {ex.GetType().Name}: {ex.Message}");
        }
        await session.SendAsync(new InterServerFrame
        {
            Opcode = stored ? InterServerOpcode.McmdInsertCoupleSkillAckOk : InterServerOpcode.McmdInsertCoupleSkillAckCancel,
            Header = new InterServerHeader
            {
                SourceServerIndex = 0,
                DestServerIndex = frame.Header.SourceServerIndex,
                CharUid = charUid,
                RequestId = frame.Header.RequestId,
            },
            Body = [],
        }, ct).ConfigureAwait(false);
    }
}
