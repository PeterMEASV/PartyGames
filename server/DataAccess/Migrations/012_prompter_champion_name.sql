-- A tournament's champion by name, so the end-of-game list of champions survives the champion
-- leaving the room (their seat, and with it their placements, is deleted when they go).
alter table prompter_rounds add column if not exists winner_name text;
