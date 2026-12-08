-- Prompter: everyone answers three short questions about the same theme, an AI turns the answers
-- into an absurd idea and a picture of it, each player presents theirs, and the room votes.

create table if not exists prompter_rounds (
    id            bigserial   primary key,
    room_code     text        not null references rooms (code) on delete cascade,
    round_number  integer     not null,
    theme_id      text        not null,
    -- Copied in so the round survives later edits to the theme bank.
    theme_title   text        not null,
    question_1    text        not null,
    question_2    text        not null,
    question_3    text        not null,
    -- 'Creating' | 'Presenting' | 'Voting'. The room's own phase covers Lobby/Playing/Reveal/Finished.
    stage         text        not null default 'Creating',
    -- The outright winner, for the leaderboard. Null on a tie, or before the votes are in.
    winner_id     uuid        references players (id) on delete set null,
    started_at    timestamptz not null default now(),
    completed_at  timestamptz,
    unique (room_code, round_number)
);

create index if not exists prompter_rounds_room_code_idx on prompter_rounds (room_code);

-- One per player per round: their answers and what was made from them.
create table if not exists prompter_entries (
    id                    bigserial   primary key,
    round_id              bigint      not null references prompter_rounds (id) on delete cascade,
    player_id             uuid        not null references players (id) on delete cascade,
    answer_1              text        not null,
    answer_2              text        not null,
    answer_3              text        not null,
    -- 'Generating' | 'Ready' | 'Failed'
    status                text        not null default 'Generating',
    -- 'Full' (idea and picture) or 'ImageOnly' (keep the idea, redraw the picture).
    pending_kind          text        not null default 'Full',
    -- Bumped on every new generation, so a slow result for an older attempt is thrown away.
    generation            integer     not null default 1,
    generation_started_at timestamptz not null default now(),
    rerolled              boolean     not null default false,
    locked                boolean     not null default false,
    title                 text,
    description           text,
    image_prompt          text,
    image_id              uuid,
    -- The idea the reroll replaced, so the writer does not hand back the same joke.
    previous_idea         text,
    failure               text,
    -- Shuffled when presenting starts; null until then.
    present_order         integer,
    presented             boolean     not null default false,
    unique (round_id, player_id)
);

create index if not exists prompter_entries_round_id_idx on prompter_entries (round_id);

-- Kept apart from the entries so the room state never drags the bytes along.
create table if not exists prompter_images (
    id         uuid        primary key,
    entry_id   bigint      not null references prompter_entries (id) on delete cascade,
    mime_type  text        not null,
    data       bytea       not null,
    created_at timestamptz not null default now()
);

create index if not exists prompter_images_entry_id_idx on prompter_images (entry_id);

create table if not exists prompter_votes (
    id           bigserial   primary key,
    round_id     bigint      not null references prompter_rounds (id) on delete cascade,
    voter_id     uuid        not null references players (id) on delete cascade,
    -- Null when the host closed voting before this player voted.
    target_id    uuid        references players (id) on delete cascade,
    submitted_at timestamptz not null default now(),
    unique (round_id, voter_id)
);

create index if not exists prompter_votes_round_id_idx on prompter_votes (round_id);
