using Dapper;
using DataAccess.Models;
using DataAccess.Rooms;
using Npgsql;

namespace DataAccess.Games.Impostor;

/// <summary>
/// The Impostor. Everyone in the room answers the same prompt except one player, picked fresh at
/// random every round, who never sees the question while answering. Then everyone votes.
/// </summary>
public sealed class ImpostorGameService(
    RoomSessionService sessions,
    GameRepository rooms,
    ImpostorRepository repository) : IGameRules
{
    public const int MinPlayers = 3;
    private const int MaxAnswerLength = 80;

    public string GameId => GameCatalog.Impostor;

    // --- IGameRules ---------------------------------------------------

    public async Task LoadStateAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room)
    {
        var state = new ImpostorState
        {
            EnabledPacks = await repository.LoadPacksAsync(connection, transaction, room.Code),
        };

        if (room.CurrentRound > 0)
        {
            state.Round = await repository.LoadRoundAsync(connection, transaction, room.Code, room.CurrentRound);
        }

        if (room.Phase == RoomPhase.Finished)
        {
            state.Tallies.AddRange(await LoadTalliesAsync(connection, transaction, room.Code));
        }

        room.GameState = state;
    }

    public Task OnJoinedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room, Player player) =>
        Task.CompletedTask;

    public async Task OnPlayerRemovedAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        Player leaving)
    {
        var state = StateOf(room);
        var round = state.Round;
        if (round is null)
        {
            return;
        }

        // The database already dropped their answer and vote rows, and nulled them out of
        // anyone else's vote.
        round.Answers.RemoveAll(a => a.PlayerId == leaving.Id);
        round.Votes.RemoveAll(v => v.VoterId == leaving.Id);

        if (round.ImpostorId == leaving.Id)
        {
            // Nobody can be scored on a round whose impostor walked out of it.
            round.ImpostorId = null;
            round.Voided = true;
            await repository.SaveRoundAsync(connection, transaction, round);
        }

        if (room.InProgress && room.Players.Count < MinPlayers)
        {
            await ResetToLobbyAsync(connection, transaction, room, state);
            return;
        }

        if (round.Voided && room.Phase == RoomPhase.Playing)
        {
            room.Phase = RoomPhase.Reveal;
            return;
        }

        await AdvanceIfCompleteAsync(connection, transaction, room, state);
    }

    // --- lobby --------------------------------------------------------

    public Task<GameResult> SetRoundsAsync(string connectionId, int rounds) =>
        sessions.AsHostInLobby(connectionId, async (connection, transaction, room, _) =>
        {
            if (rounds < Room.MinRounds || rounds > Room.MaxRounds)
            {
                return GameResult.Fail($"Pick between {Room.MinRounds} and {Room.MaxRounds} rounds.");
            }

            room.TotalRounds = rounds;
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    public Task<GameResult> SetPackAsync(string connectionId, string pack, bool enabled) =>
        sessions.AsHostInLobby(connectionId, async (connection, transaction, room, _) =>
        {
            var state = StateOf(room);
            var id = (pack ?? string.Empty).Trim().ToLowerInvariant();

            if (!ImpostorPacks.IsKnown(id))
            {
                return GameResult.Fail("That is not a pack.");
            }

            if (!enabled && state.EnabledPacks.Count == 1 && state.EnabledPacks.Contains(id))
            {
                return GameResult.Fail("Keep at least one pack on, or there is nothing to ask.");
            }

            var changed = enabled ? state.EnabledPacks.Add(id) : state.EnabledPacks.Remove(id);
            if (changed)
            {
                await repository.SavePacksAsync(connection, transaction, room.Code, state.EnabledPacks);
            }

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
            if (room.Players.Count < MinPlayers)
            {
                return GameResult.Fail($"You need at least {MinPlayers} players — one of them has to be in the dark.");
            }

            if (room.Players.FirstOrDefault(p => !p.IsConnected) is { } away)
            {
                return GameResult.Fail($"{away.Name} is away. Wait for them or remove them.");
            }

            await BeginRoundAsync(connection, transaction, room, StateOf(room));
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    // --- playing ------------------------------------------------------

    public Task<GameResult> SubmitAnswerAsync(string connectionId, string answer) =>
        sessions.InRoomAsync(connectionId, async (connection, transaction, room, me) =>
        {
            var state = StateOf(room);
            var round = state.Round;

            if (room.Phase != RoomPhase.Playing || round is null || round.Voided)
            {
                return GameResult.Fail("There is nothing to answer right now.");
            }

            if (round.Stage != ImpostorStage.Answering)
            {
                return GameResult.Fail("Answers are already in.");
            }

            if (round.AnswerBy(me.Id) is not null)
            {
                return GameResult.Fail("Your answer is already in.");
            }

            var cleaned = (answer ?? string.Empty).Trim();
            if (cleaned.Length == 0)
            {
                return GameResult.Fail("Write something — even the impostor has to.");
            }

            cleaned = Text.Truncate(cleaned, MaxAnswerLength);
            var id = await repository.InsertAnswerAsync(connection, transaction, round.Id, me.Id, cleaned);
            round.Answers.Add(new ImpostorAnswer { Id = id, PlayerId = me.Id, Text = cleaned });

            await AdvanceIfCompleteAsync(connection, transaction, room, state);
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    public Task<GameResult> SubmitVoteAsync(string connectionId, Guid suspectId) =>
        sessions.InRoomAsync(connectionId, async (connection, transaction, room, me) =>
        {
            var state = StateOf(room);
            var round = state.Round;

            if (room.Phase != RoomPhase.Playing || round is null || round.Voided)
            {
                return GameResult.Fail("There is nothing to vote on right now.");
            }

            if (round.Stage != ImpostorStage.Voting)
            {
                return GameResult.Fail("Wait until everyone has answered.");
            }

            if (round.VoteBy(me.Id) is not null)
            {
                return GameResult.Fail("Your vote is already in.");
            }

            if (suspectId == me.Id)
            {
                return GameResult.Fail("You cannot vote for yourself.");
            }

            if (room.ById(suspectId) is null)
            {
                return GameResult.Fail("They are not in this room.");
            }

            var id = await repository.InsertVoteAsync(connection, transaction, round.Id, me.Id, suspectId);
            round.Votes.Add(new ImpostorVote { Id = id, VoterId = me.Id, SuspectId = suspectId });

            await AdvanceIfCompleteAsync(connection, transaction, room, state);
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    /// <summary>The host's way past someone who dropped: they are recorded as having sat this stage out.</summary>
    public Task<GameResult> SkipAbsentAsync(string connectionId) =>
        sessions.AsHost(connectionId, async (connection, transaction, room, _) =>
        {
            var state = StateOf(room);
            var round = state.Round;

            if (room.Phase != RoomPhase.Playing || round is null || round.Voided)
            {
                return GameResult.Fail("There is no round to move along.");
            }

            var skipped = 0;
            foreach (var player in room.Players.Where(p => !p.IsConnected))
            {
                if (round.Stage == ImpostorStage.Answering && round.AnswerBy(player.Id) is null)
                {
                    var id = await repository.InsertAnswerAsync(connection, transaction, round.Id, player.Id, null);
                    round.Answers.Add(new ImpostorAnswer { Id = id, PlayerId = player.Id, Text = null });
                    skipped++;
                }
                else if (round.Stage == ImpostorStage.Voting && round.VoteBy(player.Id) is null)
                {
                    var id = await repository.InsertVoteAsync(connection, transaction, round.Id, player.Id, null);
                    round.Votes.Add(new ImpostorVote { Id = id, VoterId = player.Id, SuspectId = null });
                    skipped++;
                }
            }

            if (skipped == 0)
            {
                return GameResult.Fail("Nobody who is away is holding things up.");
            }

            await AdvanceIfCompleteAsync(connection, transaction, room, state);
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    public Task<GameResult> NextRoundAsync(string connectionId) =>
        sessions.AsHost(connectionId, async (connection, transaction, room, _) =>
        {
            if (room.Phase != RoomPhase.Reveal)
            {
                return GameResult.Fail("The round is not over yet.");
            }

            var state = StateOf(room);

            if (room.IsLastRound)
            {
                room.Phase = RoomPhase.Finished;
                // The leaderboard goes out with this same broadcast, so fetch the tallies now
                // rather than relying on the next load of an already-finished room.
                state.Tallies.AddRange(await LoadTalliesAsync(connection, transaction, room.Code));
            }
            else
            {
                await BeginRoundAsync(connection, transaction, room, state);
            }

            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    public Task<GameResult> PlayAgainAsync(string connectionId) =>
        sessions.AsHost(connectionId, async (connection, transaction, room, _) =>
        {
            if (room.Phase != RoomPhase.Finished)
            {
                return GameResult.Fail("The game is still going.");
            }

            await ResetToLobbyAsync(connection, transaction, room, StateOf(room));
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    // --- round mechanics ----------------------------------------------

    private async Task BeginRoundAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        ImpostorState state)
    {
        room.CurrentRound++;

        var used = await repository.UsedPromptsAsync(connection, transaction, room.Code);
        var prompt = ImpostorPrompts.Pick(Random.Shared, used, state.EnabledPacks);

        // Uniformly at random every round, the last impostor included. Excluding them would let
        // the room work out the answer by elimination near the end of a game.
        var impostor = room.Players[Random.Shared.Next(room.Players.Count)];

        var roundId = await repository.InsertRoundAsync(
            connection, transaction, room.Code, room.CurrentRound, prompt, impostor.Id);

        state.Round = new ImpostorRound
        {
            Id = roundId,
            Number = room.CurrentRound,
            PromptText = prompt.Text,
            PromptPack = prompt.Pack,
            Format = prompt.Format,
            EmojiCount = prompt.EmojiCount,
            AnswerHint = ImpostorPrompts.HintFor(prompt),
            ImpostorId = impostor.Id,
        };

        room.Phase = RoomPhase.Playing;
    }

    /// <summary>
    /// Moves answering → voting → reveal as soon as nobody owes anything, and scores the round
    /// on the way into the reveal.
    /// </summary>
    private async Task AdvanceIfCompleteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        ImpostorState state)
    {
        var round = state.Round;
        if (room.Phase != RoomPhase.Playing || round is null || round.Voided)
        {
            return;
        }

        if (round.Stage == ImpostorStage.Answering)
        {
            if (room.Players.Any(p => round.AnswerBy(p.Id) is null))
            {
                return;
            }

            round.Stage = ImpostorStage.Voting;
            await repository.SaveRoundAsync(connection, transaction, round);
            return;
        }

        if (room.Players.Any(p => round.VoteBy(p.Id) is null))
        {
            return;
        }

        await ScoreRoundAsync(connection, transaction, room, round);
        await repository.CompleteRoundAsync(connection, transaction, round.Id);
        room.Phase = RoomPhase.Reveal;
    }

    private async Task ScoreRoundAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        ImpostorRound round)
    {
        // The same function the reveal screen uses to explain the numbers.
        var outcome = ImpostorScoring.Score(room, round);

        foreach (var (playerId, award) in outcome.Awards)
        {
            if (room.ById(playerId) is { } player)
            {
                player.Score += award;
                await rooms.SavePlayerAsync(connection, transaction, player);
            }
        }
    }

    private async Task ResetToLobbyAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        ImpostorState state)
    {
        await repository.DeleteRoundsAsync(connection, transaction, room.Code);

        foreach (var player in room.Players)
        {
            player.Score = 0;
            await rooms.SavePlayerAsync(connection, transaction, player);
        }

        state.Round = null;
        room.Round = null;
        room.CurrentRound = 0;
        room.Phase = RoomPhase.Lobby;
    }

    /// <summary>End-of-game colour: how often each player was the impostor, and how often they spotted one.</summary>
    public static Task<IEnumerable<ImpostorTally>> LoadTalliesAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode) =>
        connection.QueryAsync<ImpostorTally>(new CommandDefinition(
            """
            select p.id as PlayerId,
                   (select count(*)::int from impostor_rounds r
                     where r.room_code = @roomCode and r.impostor_id = p.id and not r.voided) as TimesImpostor,
                   (select count(*)::int from impostor_votes v
                      join impostor_rounds r on r.id = v.round_id
                     where r.room_code = @roomCode and v.voter_id = p.id
                       and v.suspect_id = r.impostor_id and not r.voided) as TimesSpotted
            from players p
            where p.room_code = @roomCode
            """,
            new { roomCode },
            transaction));

    /// <summary>The impostor state hydrated onto this room by <see cref="LoadStateAsync"/>.</summary>
    public static ImpostorState StateOf(Room room) =>
        room.GameState as ImpostorState
        ?? throw new InvalidOperationException($"Room {room.Code} has no impostor state loaded.");
}

public sealed record ImpostorTally(Guid PlayerId, int TimesImpostor, int TimesSpotted);
