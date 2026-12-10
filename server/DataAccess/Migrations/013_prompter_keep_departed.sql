-- Keep a record of what players made after they leave, for the end-of-game gallery.
--
-- These used to follow the player's seat: deleted with it (entries, and their pictures with
-- them) or blanked (the bracket). Now the record stays, with the creator's name kept alongside,
-- and the game itself treats anyone no longer in the room as gone when it loads a live round —
-- see PrompterGameService.ApplyDepartures. Votes still go with the voter, as before.

alter table prompter_entries drop constraint if exists prompter_entries_player_id_fkey;
alter table prompter_entries add column if not exists player_name text;
update prompter_entries e
set player_name = p.name
from players p
where p.id = e.player_id and e.player_name is null;

alter table prompter_seeds drop constraint if exists prompter_seeds_player_id_fkey;

alter table prompter_matches drop constraint if exists prompter_matches_fighter_a_fkey;
alter table prompter_matches drop constraint if exists prompter_matches_fighter_b_fkey;
alter table prompter_matches drop constraint if exists prompter_matches_ai_pick_fkey;
alter table prompter_matches drop constraint if exists prompter_matches_winner_id_fkey;
