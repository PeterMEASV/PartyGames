create table if not exists rooms (
    code                text        primary key,
    phase               text        not null,
    total_score         integer     not null default 0,
    rounds_played       integer     not null default 0,
    last_clue_giver_id  uuid,
    created_at          timestamptz not null default now(),
    last_activity       timestamptz not null default now()
);

-- A seat in a room. The token is what lets a browser reclaim this seat after a reconnect,
-- so it is the player's identity; connection_id is only where they happen to be right now
-- and goes null whenever they are offline.
create table if not exists players (
    id             uuid        primary key,
    room_code      text        not null references rooms (code) on delete cascade,
    name           text        not null,
    token          text        not null unique,
    seat           smallint    not null,
    connection_id  text        unique,
    joined_at      timestamptz not null default now(),
    last_seen      timestamptz not null default now(),
    unique (room_code, seat)
);

create index if not exists players_room_code_idx on players (room_code);
create index if not exists players_connection_id_idx on players (connection_id);

alter table rooms
    drop constraint if exists rooms_last_clue_giver_fk;
alter table rooms
    add constraint rooms_last_clue_giver_fk
    foreign key (last_clue_giver_id) references players (id) on delete set null;

create table if not exists rounds (
    id                bigserial   primary key,
    room_code         text        not null references rooms (code) on delete cascade,
    round_number      integer     not null,
    theme_question    text        not null,
    theme_low_label   text        not null,
    theme_high_label  text        not null,
    value             smallint    not null check (value between 0 and 100),
    clue_giver_id     uuid        not null references players (id) on delete cascade,
    clue              text,
    guess             smallint    check (guess between 0 and 100),
    points            integer,
    verdict           text,
    started_at        timestamptz not null default now(),
    completed_at      timestamptz,
    unique (room_code, round_number)
);

create index if not exists rounds_room_code_idx on rounds (room_code);
