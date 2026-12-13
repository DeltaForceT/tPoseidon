CREATE OR REPLACE FUNCTION usps_pvp_match_insert(
    p_match_begin TIMESTAMPTZ,
    p_match_end TIMESTAMPTZ,
    p_match_type INTEGER,
    p_match_map INTEGER,
    p_match_timeout INTEGER,
    p_make_char_uid BIGINT,
    p_make_get_ladder INTEGER,
    p_make_get_exp INTEGER,
    p_make_result INTEGER,
    p_chall_char_uid BIGINT,
    p_chall_get_ladder INTEGER,
    p_chall_get_exp INTEGER,
    p_chall_result INTEGER)
RETURNS INTEGER
LANGUAGE plpgsql AS $$
DECLARE
    v_rows INTEGER;
BEGIN
    BEGIN
        IF p_make_result > 0 THEN
            UPDATE pvp_ladder
            SET pvp_ladder = pvp_ladder + p_make_get_ladder,
                match_count = LEAST(match_count + CASE WHEN p_make_result BETWEEN 1 AND 4 THEN 1 ELSE 0 END, 32767),
                win_count = LEAST(win_count + CASE WHEN p_make_result = 1 THEN 1 ELSE 0 END, 32767),
                lose_count = LEAST(lose_count + CASE WHEN p_make_result = 2 THEN 1 ELSE 0 END, 32767),
                draw_count = LEAST(draw_count + CASE WHEN p_make_result = 3 THEN 1 ELSE 0 END, 32767),
                disc_count = LEAST(disc_count + CASE WHEN p_make_result = 4 THEN 1 ELSE 0 END, 32767)
            WHERE char_uid = p_make_char_uid;
            GET DIAGNOSTICS v_rows = ROW_COUNT;
            IF v_rows <> 1 THEN
                RAISE EXCEPTION 'usps_pvp_match_insert 101' USING ERRCODE = 'PV101';
            END IF;
            INSERT INTO pvp_match (match_begin, match_end, match_type, match_map, match_timeout,
                                   join_type, char_uid, match_char_uid, get_ladder, get_exp, match_result)
            VALUES (p_match_begin, p_match_end, p_match_type, p_match_map, p_match_timeout,
                    0, p_make_char_uid, p_chall_char_uid, p_make_get_ladder, p_make_get_exp, p_make_result);
        END IF;
        IF p_chall_result > 0 THEN
            UPDATE pvp_ladder
            SET pvp_ladder = pvp_ladder + p_chall_get_ladder,
                match_count = LEAST(match_count + CASE WHEN p_chall_result BETWEEN 1 AND 4 THEN 1 ELSE 0 END, 32767),
                win_count = LEAST(win_count + CASE WHEN p_chall_result = 1 THEN 1 ELSE 0 END, 32767),
                lose_count = LEAST(lose_count + CASE WHEN p_chall_result = 2 THEN 1 ELSE 0 END, 32767),
                draw_count = LEAST(draw_count + CASE WHEN p_chall_result = 3 THEN 1 ELSE 0 END, 32767),
                disc_count = LEAST(disc_count + CASE WHEN p_chall_result = 4 THEN 1 ELSE 0 END, 32767)
            WHERE char_uid = p_chall_char_uid;
            GET DIAGNOSTICS v_rows = ROW_COUNT;
            IF v_rows <> 1 THEN
                RAISE EXCEPTION 'usps_pvp_match_insert 102' USING ERRCODE = 'PV102';
            END IF;
            INSERT INTO pvp_match (match_begin, match_end, match_type, match_map, match_timeout,
                                   join_type, char_uid, match_char_uid, get_ladder, get_exp, match_result)
            VALUES (p_match_begin, p_match_end, p_match_type, p_match_map, p_match_timeout,
                    1, p_chall_char_uid, p_make_char_uid, p_chall_get_ladder, p_chall_get_exp, p_chall_result);
        END IF;
    EXCEPTION
        WHEN SQLSTATE 'PV101' THEN
            RETURN 101;
        WHEN SQLSTATE 'PV102' THEN
            RETURN 102;
    END;
    RETURN 0;
END
$$;
