-- The Impostor: everyone answers the same prompt except one player, who never sees it.

-- Per-room settings for this game. Procent's settings still live on `rooms` (mode, enabled_packs,
-- last_clue_giver_id); new games keep theirs in their own table instead of widening the shared one.
create table if not exists impostor_settings (
    room_code     text primary key references rooms (code) on delete cascade,
    enabled_packs text[] not null default '{likely,numbers,emoji,confessions,favourites}'
);

create table if not exists impostor_rounds (
    id             bigserial   primary key,
    room_code      text        not null references rooms (code) on delete cascade,
    round_number   integer     not null,
    prompt_text    text        not null,
    prompt_pack    text        not null,
    answer_format  text        not null,
    emoji_count    integer     not null default 3,
    -- Null once that player leaves the room; the round is then voided.
    impostor_id    uuid        references players (id) on delete set null,
    -- 'Answering' | 'Voting'. The room's own phase covers Lobby/Playing/Reveal/Finished.
    stage          text        not null default 'Answering',
    voided         boolean     not null default false,
    started_at     timestamptz not null default now(),
    completed_at   timestamptz,
    unique (room_code, round_number)
);

create index if not exists impostor_rounds_room_code_idx on impostor_rounds (room_code);

create table if not exists impostor_answers (
    id           bigserial   primary key,
    round_id     bigint      not null references impostor_rounds (id) on delete cascade,
    player_id    uuid        not null references players (id) on delete cascade,
    -- Null when the host skipped a player who was away.
    answer       text,
    submitted_at timestamptz not null default now(),
    unique (round_id, player_id)
);

create index if not exists impostor_answers_round_id_idx on impostor_answers (round_id);

create table if not exists impostor_votes (
    id           bigserial   primary key,
    round_id     bigint      not null references impostor_rounds (id) on delete cascade,
    voter_id     uuid        not null references players (id) on delete cascade,
    -- Null when the host skipped a player who was away.
    suspect_id   uuid        references players (id) on delete cascade,
    submitted_at timestamptz not null default now(),
    unique (round_id, voter_id)
);

create index if not exists impostor_votes_round_id_idx on impostor_votes (round_id);
