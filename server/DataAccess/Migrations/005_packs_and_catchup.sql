-- The single adult switch becomes a set of packs the host can turn on and off individually.
-- Everything but the unhinged pack is on by default; rooms that had adult themes on keep them.
alter table rooms add column enabled_packs text[] not null
    default '{games,food,animals,people,places,objects,activities,words}';

update rooms set enabled_packs = array_append(enabled_packs, 'unhinged') where adult_themes;

alter table rooms drop column adult_themes;

-- Who gets the catch-up multiplier this round (player ids in free-for-all, team ids in teams),
-- decided when the round starts so it does not shift as guesses come in.
alter table rounds add column boosted_ids uuid[] not null default '{}';

-- Which pack the round's theme came from, so history reads back the same way it was drawn.
-- Rounds from before packs existed get 'words' as a harmless placeholder.
alter table rounds add column theme_pack text not null default 'words';
