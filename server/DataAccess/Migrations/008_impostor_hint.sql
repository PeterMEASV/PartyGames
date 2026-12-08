-- The impostor's hint is now per-prompt ("a food", "a number of hours") rather than derived from
-- the answer format alone. Stored on the round so a round keeps the hint it was played with, even
-- if the prompt catalogue is edited later. Rounds from before this fall back to the format hint.
alter table impostor_rounds add column answer_hint text not null default '';
