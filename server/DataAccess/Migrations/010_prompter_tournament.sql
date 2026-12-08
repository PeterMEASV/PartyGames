-- Prompter's second mode. FFA is the original: everyone presents, everyone votes, points per vote.
-- Tournament: everyone makes a fighter, and the fighters meet in a single-elimination bracket.
-- Each fight is written and painted by the AI; the players not in it vote on who won.

create table if not exists prompter_settings (
    room_code text primary key references rooms (code) on delete cascade,
    -- 'Ffa' | 'Tournament'
    mode      text not null default 'Ffa'
);

-- Stored per round too, so a round always plays out as the mode it started in.
alter table prompter_rounds add column if not exists mode text not null default 'Ffa';

-- The bracket's opening positions, byes included as rows with no player. A player who leaves
-- becomes a hole here, which the bracket treats exactly like a bye.
create table if not exists prompter_seeds (
    round_id  bigint  not null references prompter_rounds (id) on delete cascade,
    slot      integer not null,
    player_id uuid    references players (id) on delete set null,
    primary key (round_id, slot)
);

create table if not exists prompter_matches (
    id                    bigserial   primary key,
    round_id              bigint      not null references prompter_rounds (id) on delete cascade,
    -- 1 for the opening round, up to the final.
    bracket_round         integer     not null,
    slot                  integer     not null,
    -- 'Bracket' | 'ThirdPlace'
    kind                  text        not null default 'Bracket',
    fighter_a             uuid        references players (id) on delete set null,
    fighter_b             uuid        references players (id) on delete set null,
    -- 'Generating' | 'Ready' | 'Failed'
    status                text        not null default 'Generating',
    generation            integer     not null default 1,
    generation_started_at timestamptz not null default now(),
    title                 text,
    story                 text,
    image_prompt          text,
    image_id              uuid,
    -- The AI's own call: kept from the players until the vote is in, and breaks a tied vote.
    ai_pick               uuid        references players (id) on delete set null,
    verdict               text,
    failure               text,
    decided               boolean     not null default false,
    winner_id             uuid        references players (id) on delete set null,
    -- The host has moved past the result screen.
    closed                boolean     not null default false,
    unique (round_id, bracket_round, slot, kind)
);

create index if not exists prompter_matches_round_id_idx on prompter_matches (round_id);

create table if not exists prompter_match_votes (
    id        bigserial primary key,
    match_id  bigint    not null references prompter_matches (id) on delete cascade,
    voter_id  uuid      not null references players (id) on delete cascade,
    -- Null when the host closed the vote before this player voted.
    pick_id   uuid      references players (id) on delete cascade,
    unique (match_id, voter_id)
);

create index if not exists prompter_match_votes_match_id_idx on prompter_match_votes (match_id);

-- Where everyone finished, written when a tournament ends. Feeds the end-of-game medal table.
create table if not exists prompter_placements (
    round_id  bigint  not null references prompter_rounds (id) on delete cascade,
    player_id uuid    not null references players (id) on delete cascade,
    place     integer not null,
    primary key (round_id, player_id)
);

-- Fights have pictures too. An image belongs to an entry or to a match.
alter table prompter_images alter column entry_id drop not null;
alter table prompter_images add column if not exists match_id bigint references prompter_matches (id) on delete cascade;
create index if not exists prompter_images_match_id_idx on prompter_images (match_id);
