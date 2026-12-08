-- Rooms now hold any number of players, a host, a mode and a round budget.
alter table rooms add column mode          text    not null default 'FreeForAll';
alter table rooms add column total_rounds  integer not null default 6;
alter table rooms add column current_round integer not null default 0;
alter table rooms add column host_player_id uuid   references players (id) on delete set null;
alter table rooms drop column total_score;
alter table rooms drop column rounds_played;

-- A team is a pair. In free-for-all there are no teams and every player is in one big group.
create table if not exists teams (
    id                 uuid        primary key,
    room_code          text        not null references rooms (code) on delete cascade,
    ordinal            integer     not null,
    score              integer     not null default 0,
    last_clue_giver_id uuid,
    unique (room_code, ordinal)
);

alter table players add column score   integer not null default 0;
alter table players add column team_id uuid    references teams (id) on delete set null;

-- Rounds no longer carry the clue and guess themselves: with several groups there are several
-- of each. The old shape had only throwaway dev rooms in it, so it is simply replaced.
drop table if exists rounds;

create table rounds (
    id                bigserial   primary key,
    room_code         text        not null references rooms (code) on delete cascade,
    round_number      integer     not null,
    theme_question    text        not null,
    theme_low_label   text        not null,
    theme_high_label  text        not null,
    value             smallint    not null check (value between 0 and 100),
    started_at        timestamptz not null default now(),
    completed_at      timestamptz,
    unique (room_code, round_number)
);

create index if not exists rounds_room_code_idx on rounds (room_code);

-- One row per group per round, created when the round starts so it also records who the clue
-- giver is. team_id is null in free-for-all. A voided row is a group that sat the round out.
create table clues (
    id             bigserial   primary key,
    round_id       bigint      not null references rounds (id) on delete cascade,
    team_id        uuid        references teams (id) on delete cascade,
    clue_giver_id  uuid        references players (id) on delete set null,
    clue           text,
    points         integer,
    voided         boolean     not null default false,
    submitted_at   timestamptz,
    unique nulls not distinct (round_id, team_id)
);

create index if not exists clues_round_id_idx on clues (round_id);

-- A null guess is a player the host skipped because they were away.
create table guesses (
    id            bigserial   primary key,
    round_id      bigint      not null references rounds (id) on delete cascade,
    player_id     uuid        not null references players (id) on delete cascade,
    guess         smallint    check (guess between 0 and 100),
    points        integer     not null default 0,
    submitted_at  timestamptz not null default now(),
    unique (round_id, player_id)
);

create index if not exists guesses_round_id_idx on guesses (round_id);
create index if not exists guesses_player_id_idx on guesses (player_id);
