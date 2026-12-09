namespace tPoseidon.Core.Data.Postgres;

internal static class GuildMemberSql
{
    public const string RegradeByPoint = """
        UPDATE guild_member m SET grade_code = CASE
            WHEN m.member_point >= (SELECT grade_point FROM guild_grade WHERE guild_code = m.guild_code AND grade_code = 4) THEN 4
            WHEN m.member_point >= (SELECT grade_point FROM guild_grade WHERE guild_code = m.guild_code AND grade_code = 5) THEN 5
            WHEN m.member_point >= (SELECT grade_point FROM guild_grade WHERE guild_code = m.guild_code AND grade_code = 6) THEN 6
            ELSE 7 END
        WHERE m.char_uid = @c AND m.grade_code >= 4
        """;
}
