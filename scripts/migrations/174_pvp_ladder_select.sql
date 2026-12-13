CREATE OR REPLACE FUNCTION usps_pvp_ladder_select(p_char_uid BIGINT)
RETURNS TABLE (ladder INTEGER, matches SMALLINT, wins SMALLINT, losses SMALLINT, disc SMALLINT)
LANGUAGE plpgsql AS $$
BEGIN
    RETURN QUERY
        SELECT l.pvp_ladder, l.match_count, l.win_count, l.lose_count, l.disc_count
        FROM pvp_ladder l
        WHERE l.char_uid = p_char_uid;
    IF FOUND THEN
        RETURN;
    END IF;
    INSERT INTO pvp_ladder (char_uid, pvp_ladder, match_count, win_count, lose_count, draw_count, disc_count)
    VALUES (p_char_uid, 1000, 0, 0, 0, 0, 0);
    RETURN QUERY SELECT 1000, 0::SMALLINT, 0::SMALLINT, 0::SMALLINT, 0::SMALLINT;
END
$$;
