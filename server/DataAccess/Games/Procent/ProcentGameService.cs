using System.Security.Cryptography;
using DataAccess.Models;
using DataAccess.Rooms;
using Npgsql;

namespace DataAccess.Games.Procent;

/// <summary>
/// The rules of Quick Procent. Rooms, seats, tokens and the host are the shared layer's job
/// (<see cref="RoomSessionService"/>); this class owns settings, teams, rounds and scoring, and
/// tells the shared layer what to do on join and on leave through <see cref="IGameRules"/>.
/// </summary>
public sealed class ProcentGameService(RoomSessionService sessions, GameRepository repository) : IGameRules
{
    private const int MinValue = 0;
    private const int MaxValue = 100;
    private const int MaxClueLength = 60;

    public string GameId => GameCatalog.Procent;

    // --- IGameRules ---------------------------------------------------

    public Task LoadStateAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room) =>
        repository.LoadProcentStateAsync(connection, transaction, room);

    public async Task OnJoinedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room, Player player)
    {
        if (room.Mode == GameMode.Teams)
        {
            await SeatInTeamAsync(connection, transaction, room, player);
        }
    }

    public async Task OnPlayerRemovedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room, Player leaving)
    {
        if (room.Round is not null)
        {
            // The database already nulled the giver on their clue and dropped their guesses.
            foreach (var clue in room.Round.Clues.Where(c => c.ClueGiverId == leaving.Id))
            {
                clue.ClueGiverId = null;
            }

            room.Round.Guesses.RemoveAll(g => g.PlayerId == leaving.Id);
        }

        if (room.Phase == RoomPhase.Lobby)
        {
            await DropTeamIfEmptyAsync(connection, transaction, room, leaving.TeamId);
        }

        if (room.InProgress && room.Players.Count < 2)
        {
            // Nobody left to play against. Back to the lobby rather than a game that cannot end.
            await ResetToLobbyAsync(connection, transaction, room);
        }
        else
        {
            await SettleRoundIfCompleteAsync(connection, transaction, room);
        }
    }

    // --- lobby --------------------------------------------------------

    public Task<GameResult> SetModeAsync(string connectionId, string mode) =>
        sessions.AsHostInLobby(connectionId, async (connection, transaction, room, _) =>
        {
            if (!Enum.TryParse<GameMode>(mode, ignoreCase: true, out var parsed))
            {
                return GameResult.Fail("That is not a game mode.");
            }

            if (parsed == room.Mode)
            {
                return GameResult.Success(room);
            }

            room.Mode = parsed;
            if (parsed == GameMode.Teams)
            {
                await FormTeamsAsync(connection, transaction, room, shuffle: false);
            }
            else
            {
                await ClearTeamsAsync(connection, transaction, room);
            }

            await repository.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    public Task<GameResult> SetRoundsAsync(string connectionId, int rounds) =>
        sessions.AsHostInLobby(connectionId, async (connection, transaction, room, _) =>
        {
            if (rounds < Room.MinRounds || rounds > Room.MaxRounds)
            {
                return GameResult.Fail($"Pick between {Room.MinRounds} and {Room.MaxRounds} rounds.");
            }

            room.TotalRounds = rounds;
            await repository.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    public Task<GameResult> SetPackAsync(string connectionId, string pack, bool enabled) =>
        sessions.AsHostInLobby(connectionId, async (connection, transaction, room, _) =>
        {
            var id = (pack ?? string.Empty).Trim().ToLowerInvariant();
            if (!ThemePacks.IsKnown(id))
            {
                return GameResult.Fail("That is not a pack.");
            }

            if (!enabled && room.EnabledPacks.Count == 1 && room.EnabledPacks.Contains(id))
            {
                return GameResult.Fail("Keep at least one pack on, or there is nothing to play.");
            }

            var changed = enabled ? room.EnabledPacks.Add(id) : room.EnabledPacks.Remove(id);
            if (changed)
            {
                await repository.SaveRoomAsync(connection, transaction, room);
            }

            return GameResult.Success(room);
        });

    public Task<GameResult> ShuffleTeamsAsync(string connectionId) =>
        sessions.AsHostInLobby(connectionId, async (connection, transaction, room, _) =>
        {
            if (room.Mode != GameMode.Teams)
            {
                return GameResult.Fail("There are no teams in free-for-all.");
            }

            await FormTeamsAsync(connection, transaction, room, shuffle: true);
            await repository.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    /// <summary>Any player can move themselves into a team that still has room.</summary>
    public Task<GameResult> ChooseTeamAsync(string connectionId, int ordinal) =>
        sessions.InRoomAsync(connectionId, async (connection, transaction, room, me) =>
        {
            if (room.Phase != RoomPhase.Lobby)
            {
                return GameResult.Fail("Teams are locked once the game starts.");
            }

            if (room.Mode != GameMode.Teams)
            {
                return GameResult.Fail("There are no teams in free-for-all.");
            }

            var team = room.Teams.FirstOrDefault(t => t.Ordinal == ordinal);
            if (team is null)
            {
                return GameResult.Fail("No such team.");
            }

            if (team.Id == me.TeamId)
            {
                return GameResult.Success(room);
            }

            if (room.GroupOf(team.Id).Count() >= Room.TeamSize)
            {
                return GameResult.Fail($"{team.Name} is full.");
            }

            var previous = me.TeamId;
            me.TeamId = team.Id;
            await repository.SavePlayerAsync(connection, transaction, me);
            await DropTeamIfEmptyAsync(connection, transaction, room, previous);
            await repository.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    public Task<GameResult> KickPlayerAsync(string connectionId, Guid playerId) =>
        sessions.AsHostInLobby(connectionId, async (connection, transaction, room, me) =>
        {
            var target = room.ById(playerId);
            if (target is null)
            {
                return GameResult.Fail("They are not in this room.");
            }

            if (target.Id == me.Id)
            {
                return GameResult.Fail("Use Leave room for that.");
            }

            var kickedConnection = target.ConnectionId;
            await sessions.RemovePlayerAsync(this, connection, transaction, room, target);
            return GameResult.Success(room) with { KickedConnectionId = kickedConnection };
        });

    public Task<GameResult> StartGameAsync(string connectionId) =>
        sessions.AsHostInLobby(connectionId, async (connection, transaction, room, _) =>
        {
            if (room.Players.Count < 2)
            {
                return GameResult.Fail("You need at least two players.");
            }

            if (room.Players.Any(p => !p.IsConnected))
            {
                var away = room.Players.First(p => !p.IsConnected);
                return GameResult.Fail($"{away.Name} is away. Wait for them or remove them.");
            }

            if (room.Mode == GameMode.Teams)
            {
                if (room.Players.Count < 2 * Room.TeamSize)
                {
                    return GameResult.Fail("Teams needs at least four players — two teams to compete.");
                }

                if (room.Players.Count % Room.TeamSize != 0)
                {
                    return GameResult.Fail("Teams needs an even number of players.");
                }

                var short_ = room.Teams.FirstOrDefault(t => room.GroupOf(t.Id).Count() != Room.TeamSize);
                if (short_ is not null)
                {
                    return GameResult.Fail($"{short_.Name} does not have two players.");
                }
            }

            await BeginRoundAsync(connection, transaction, room);
            await repository.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    // --- playing ------------------------------------------------------

    public Task<GameResult> SubmitClueAsync(string connectionId, string clue) =>
        sessions.InRoomAsync(connectionId, async (connection, transaction, room, me) =>
        {
            if (room.Phase != RoomPhase.Playing || room.Round is null)
            {
                return GameResult.Fail("Nobody is waiting for a clue right now.");
            }

            var mine = room.Round.Clues.FirstOrDefault(c => c.ClueGiverId == me.Id);
            if (mine is null)
            {
                return GameResult.Fail("You are guessing this round, not giving the clue.");
            }

            if (mine.Submitted)
            {
                return GameResult.Fail("Your clue is already in.");
            }

            var cleaned = (clue ?? string.Empty).Trim();
            if (cleaned.Length == 0)
            {
                return GameResult.Fail("Give them something to work with.");
            }

            mine.Text = Text.Truncate(cleaned, MaxClueLength);
            await repository.SaveClueAsync(connection, transaction, mine);
            await SettleRoundIfCompleteAsync(connection, transaction, room);
            await repository.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    public Task<GameResult> SubmitGuessAsync(string connectionId, int guess) =>
        sessions.InRoomAsync(connectionId, async (connection, transaction, room, me) =>
        {
            if (room.Phase != RoomPhase.Playing || room.Round is null)
            {
                return GameResult.Fail("There is nothing to guess right now.");
            }

            var round = room.Round;
            var groupClue = round.ClueFor(room.Mode == GameMode.Teams ? me.TeamId : null);

            if (groupClue is null || groupClue.Voided)
            {
                return GameResult.Fail("Your group is sitting this round out.");
            }

            if (groupClue.ClueGiverId == me.Id)
            {
                return GameResult.Fail("You already know the answer.");
            }

            if (!groupClue.Submitted)
            {
                return GameResult.Fail("The clue is not in yet.");
            }

            if (round.GuessBy(me.Id) is not null)
            {
                return GameResult.Fail("Your guess is already locked in.");
            }

            var clamped = Math.Clamp(guess, MinValue, MaxValue);
            var points = Scoring.Points(round.Value, clamped);
            if (IsBoosted(room, round, me))
            {
                points = Scoring.Boost(points);
            }

            var id = await repository.InsertGuessAsync(connection, transaction, round.Id, me.Id, clamped, points);
            round.Guesses.Add(new Guess { Id = id, PlayerId = me.Id, Value = clamped, Points = points });

            me.Score += points;
            await repository.SavePlayerAsync(connection, transaction, me);

            if (room.TeamById(me.TeamId) is { } team)
            {
                team.Score += points;
                await repository.SaveTeamAsync(connection, transaction, team);
            }

            await SettleRoundIfCompleteAsync(connection, transaction, room);
            await repository.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    /// <summary>
    /// The host's way past a player who dropped mid-round: an absent guesser is recorded as a
    /// skip (no points), and a group whose absent giver never sent a clue sits the round out.
    /// </summary>
    public Task<GameResult> SkipAbsentAsync(string connectionId) =>
        sessions.AsHost(connectionId, async (connection, transaction, room, _) =>
        {
            if (room.Phase != RoomPhase.Playing || room.Round is null)
            {
                return GameResult.Fail("There is no round to move along.");
            }

            var round = room.Round;
            var skipped = 0;

            foreach (var clue in round.Clues)
            {
                var giver = room.ById(clue.ClueGiverId);
                if (!clue.Settled && giver is { IsConnected: false })
                {
                    clue.Voided = true;
                    await repository.SaveClueAsync(connection, transaction, clue);
                    skipped++;
                    continue;
                }

                if (!clue.Submitted)
                {
                    continue;
                }

                foreach (var guesser in room.GuessersFor(clue))
                {
                    if (guesser.IsConnected || round.GuessBy(guesser.Id) is not null)
                    {
                        continue;
                    }

                    var id = await repository.InsertGuessAsync(connection, transaction, round.Id, guesser.Id, null, 0);
                    round.Guesses.Add(new Guess { Id = id, PlayerId = guesser.Id, Value = null, Points = 0 });
                    skipped++;
                }
            }

            if (skipped == 0)
            {
                return GameResult.Fail("Nobody who is away is holding things up.");
            }

            await SettleRoundIfCompleteAsync(connection, transaction, room);
            await repository.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    public Task<GameResult> NextRoundAsync(string connectionId) =>
        sessions.AsHost(connectionId, async (connection, transaction, room, _) =>
        {
            if (room.Phase != RoomPhase.Reveal)
            {
                return GameResult.Fail("The round is not over yet.");
            }

            if (room.IsLastRound)
            {
                room.Phase = RoomPhase.Finished;
                // The leaderboard goes out with this same broadcast, so fetch it now rather than
                // relying on the next load of an already-finished room.
                room.BestGuesses.AddRange(
                    await GameRepository.LoadBestGuessesAsync(connection, transaction, room.Code));
            }
            else
            {
                await BeginRoundAsync(connection, transaction, room);
            }

            await repository.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    /// <summary>Back to the lobby with the same people and settings, scores wiped.</summary>
    public Task<GameResult> PlayAgainAsync(string connectionId) =>
        sessions.AsHost(connectionId, async (connection, transaction, room, _) =>
        {
            if (room.Phase != RoomPhase.Finished)
            {
                return GameResult.Fail("The game is still going.");
            }

            await ResetToLobbyAsync(connection, transaction, room);
            await repository.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    // --- round mechanics ----------------------------------------------

    /// <summary>Rolls the next round: one theme, one secret, and a clue giver for every group.</summary>
    private async Task BeginRoundAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room)
    {
        room.CurrentRound++;
        var used = await repository.UsedThemeQuestionsAsync(connection, transaction, room.Code);
        var theme = Themes.Pick(Random.Shared, used, room.EnabledPacks);
        var value = RandomNumberGenerator.GetInt32(MinValue, MaxValue + 1);

        // Catch-up is decided from the scores as they stand right now, and then fixed for the
        // round, so it cannot flip halfway through as guesses land.
        var boosted = room.CatchUpIds().ToHashSet();

        var roundId = await repository.InsertRoundAsync(
            connection, transaction, room.Code, room.CurrentRound, theme, value, boosted);

        var round = new Round
        {
            Id = roundId,
            Number = room.CurrentRound,
            Theme = theme,
            Value = value,
            BoostedIds = boosted,
        };

        if (room.Mode == GameMode.FreeForAll)
        {
            var giver = NextInRotation(room.Players, room.LastClueGiverId);
            room.LastClueGiverId = giver.Id;
            round.Clues.Add(await AddClueAsync(connection, transaction, roundId, null, giver.Id));
        }
        else
        {
            foreach (var team in room.Teams)
            {
                var members = room.GroupOf(team.Id).ToList();
                if (members.Count < Room.TeamSize)
                {
                    // A team down to one player cannot pass a clue to anyone; they sit out.
                    continue;
                }

                var giver = NextInRotation(members, team.LastClueGiverId);
                team.LastClueGiverId = giver.Id;
                await repository.SaveTeamAsync(connection, transaction, team);
                round.Clues.Add(await AddClueAsync(connection, transaction, roundId, team.Id, giver.Id));
            }
        }

        room.Round = round;
        room.Phase = RoomPhase.Playing;
    }

    private async Task<Clue> AddClueAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long roundId,
        Guid? teamId,
        Guid giverId)
    {
        var id = await repository.InsertClueAsync(connection, transaction, roundId, teamId, giverId);
        return new Clue { Id = id, TeamId = teamId, ClueGiverId = giverId };
    }

    /// <summary>The player seated after the last giver, wrapping round; the first seat if that player is gone.</summary>
    private static Player NextInRotation(IEnumerable<Player> candidates, Guid? lastGiverId)
    {
        var ordered = candidates.OrderBy(p => p.Seat).ToList();
        var lastIndex = ordered.FindIndex(p => p.Id == lastGiverId);
        return ordered[(lastIndex + 1) % ordered.Count];
    }

    /// <summary>
    /// Once nobody owes anything, pays the clue givers, stamps the round and moves to the reveal.
    /// Guessers were paid as they guessed.
    /// </summary>
    private async Task SettleRoundIfCompleteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room)
    {
        if (room.Phase != RoomPhase.Playing || room.Round is null || !room.RoundIsComplete())
        {
            return;
        }

        var round = room.Round;

        foreach (var clue in round.Clues.Where(c => c.Submitted))
        {
            var earned = room.GuessersFor(clue)
                .Select(p => round.GuessBy(p.Id))
                .Where(g => g is { Skipped: false })
                .Select(g => g!.Points)
                .ToList();

            var giver = room.ById(clue.ClueGiverId);
            var mean = Scoring.ClueGiverPoints(earned);
            clue.Points = giver is not null && IsBoosted(room, round, giver) ? Scoring.Boost(mean) : mean;
            await repository.SaveClueAsync(connection, transaction, clue);

            if (giver is not null)
            {
                giver.Score += clue.Points.Value;
                await repository.SavePlayerAsync(connection, transaction, giver);
            }
        }

        await repository.CompleteRoundAsync(connection, transaction, round.Id);
        room.Phase = RoomPhase.Reveal;
    }

    private async Task ResetToLobbyAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room)
    {
        await repository.DeleteRoundsAsync(connection, transaction, room.Code);

        foreach (var player in room.Players)
        {
            player.Score = 0;
            await repository.SavePlayerAsync(connection, transaction, player);
        }

        foreach (var team in room.Teams)
        {
            team.Score = 0;
            team.LastClueGiverId = null;
            await repository.SaveTeamAsync(connection, transaction, team);
        }

        room.Round = null;
        room.CurrentRound = 0;
        room.LastClueGiverId = null;
        room.Phase = RoomPhase.Lobby;
    }

    /// <summary>Whether this player's earnings this round get the catch-up multiplier.</summary>
    private static bool IsBoosted(Room room, Round round, Player player) =>
        room.Mode == GameMode.FreeForAll
            ? round.BoostedIds.Contains(player.Id)
            : player.TeamId is { } teamId && round.BoostedIds.Contains(teamId);

    // --- team mechanics -----------------------------------------------

    /// <summary>Puts every player into a pair by seat order (or at random), rebuilding the teams.</summary>
    private async Task FormTeamsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room, bool shuffle)
    {
        await ClearTeamsAsync(connection, transaction, room);

        var order = shuffle
            ? room.Players.OrderBy(_ => Random.Shared.Next()).ToList()
            : room.Players.OrderBy(p => p.Seat).ToList();

        for (var i = 0; i < order.Count; i += Room.TeamSize)
        {
            var team = new Team { Id = Guid.NewGuid(), Ordinal = i / Room.TeamSize + 1 };
            room.Teams.Add(team);
            await repository.InsertTeamAsync(connection, transaction, room.Code, team);

            foreach (var player in order.Skip(i).Take(Room.TeamSize))
            {
                player.TeamId = team.Id;
                await repository.SavePlayerAsync(connection, transaction, player);
            }
        }
    }

    private async Task ClearTeamsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room)
    {
        foreach (var player in room.Players.Where(p => p.TeamId is not null))
        {
            player.TeamId = null;
            await repository.SavePlayerAsync(connection, transaction, player);
        }

        foreach (var team in room.Teams)
        {
            await repository.DeleteTeamAsync(connection, transaction, team.Id);
        }

        room.Teams.Clear();
    }

    /// <summary>A newcomer takes the first open slot, or opens a new team.</summary>
    private async Task SeatInTeamAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room, Player player)
    {
        var open = room.Teams.FirstOrDefault(t => room.GroupOf(t.Id).Count(p => p.Id != player.Id) < Room.TeamSize);
        if (open is null)
        {
            var nextOrdinal = room.Teams.Count == 0 ? 1 : room.Teams.Max(t => t.Ordinal) + 1;
            open = new Team { Id = Guid.NewGuid(), Ordinal = nextOrdinal };
            room.Teams.Add(open);
            await repository.InsertTeamAsync(connection, transaction, room.Code, open);
        }

        player.TeamId = open.Id;
    }

    private async Task DropTeamIfEmptyAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room, Guid? teamId)
    {
        var team = room.TeamById(teamId);
        if (team is null || room.GroupOf(team.Id).Any())
        {
            return;
        }

        await repository.DeleteTeamAsync(connection, transaction, team.Id);
        room.Teams.Remove(team);
    }
}
