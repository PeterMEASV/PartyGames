-- Rooms created before 002 have no host. Give each one to whoever holds the lowest seat, which is
-- the same rule the game uses when a host leaves.
update rooms r
set host_player_id = (
    select p.id
    from players p
    where p.room_code = r.code
    order by p.seat
    limit 1
)
where r.host_player_id is null;
