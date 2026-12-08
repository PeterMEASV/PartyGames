-- Host-controlled: whether the adult spectrums are mixed into this room's draw. Off by default
-- so a room has to opt in.
alter table rooms add column adult_themes boolean not null default false;
