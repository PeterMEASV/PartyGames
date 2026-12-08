-- A room belongs to one game. Every room so far is Quick Procent; new games get their own id
-- (see DataAccess/Games.cs) and a code from one game cannot be joined through another.
alter table rooms add column game text not null default 'procent';
create index if not exists rooms_game_idx on rooms (game);
