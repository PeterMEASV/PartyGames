-- Intro screens. A presenter's idea stays hidden behind a "<name>'s idea" card until they show
-- it; a tournament shows the bracket before each of its rounds until the host starts that round.

alter table prompter_entries add column if not exists shown boolean not null default false;

-- The bracket round (1 = first) whose overview the host has moved past. 0: none yet.
alter table prompter_rounds add column if not exists bracket_shown integer not null default 0;
