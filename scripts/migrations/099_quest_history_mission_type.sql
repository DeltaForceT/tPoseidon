ALTER TABLE quest_history DROP CONSTRAINT IF EXISTS quest_history_quest_type_check;
ALTER TABLE quest_history ADD CONSTRAINT quest_history_quest_type_check
    CHECK (quest_type BETWEEN 1 AND 10);

ALTER TABLE quest_history_log DROP CONSTRAINT IF EXISTS quest_history_log_quest_type_check;
ALTER TABLE quest_history_log ADD CONSTRAINT quest_history_log_quest_type_check
    CHECK (quest_type BETWEEN 1 AND 10);
