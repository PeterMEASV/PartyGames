using DataAccess.Models;
using DataAccess.Rooms;
using Npgsql;

namespace DataAccess.Games.Prompter;

/// <summary>
/// Prompter. Every round has one theme; everyone answers its three questions in a few words, an AI
/// writer turns the answers into an absurd idea and an AI illustrator draws it. Each player can
/// reroll once — and a reroll is final. Then everyone presents, and everyone votes.
/// </summary>
public sealed partial class PrompterGameService(
    RoomSessionService sessions,
    GameRepository rooms,
    PrompterRepository repository,
    IPrompterGenerationQueue queue) : IGameRules
{
    /// <summary>FFA needs someone else to vote for.</summary>
    public const int MinPlayers = 3;

    /// <summary>A tournament can be a single fight, with the AI as the judge.</summary>
    public const int MinTournamentPlayers = 2;

    public static int MinPlayersFor(PrompterMode mode) =>
        mode == PrompterMode.Tournament ? MinTournamentPlayers : MinPlayers;
    public const int MinRounds = 1;
    public const int MaxRounds = 10;
    public const int DefaultRounds = 3;

    /// <summary>
    /// A generation still marked in progress after this long was lost — a restart mid-call, say.
    /// Comfortably longer than the writer's and illustrator's own timeouts put together.
    /// </summary>
    public static readonly TimeSpan GenerationGiveUp = TimeSpan.FromMinutes(4);

    public string GameId => GameCatalog.Prompter;

    // --- IGameRules ---------------------------------------------------

    public async Task LoadStateAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room)
    {
        // Rooms start at the shared default round count, which is above this game's cap.
        if (room.Phase == RoomPhase.Lobby && room.TotalRounds > MaxRounds)
        {
            room.TotalRounds = DefaultRounds;
            await rooms.SaveRoomAsync(connection, transaction, room);
        }

        var state = new PrompterState
        {
            Mode = await repository.LoadModeAsync(connection, transaction, room.Code),
        };

        if (room.CurrentRound > 0)
        {
            state.Round = await repository.LoadRoundAsync(connection, transaction, room.Code, room.CurrentRound);
            if (state.Round is { } round)
            {
                // Finished: the round is only looked back on, so it keeps everyone in it.
                if (room.Phase is RoomPhase.Playing or RoomPhase.Reveal)
                {
                    ApplyDepartures(room, round);
                }

                await GiveUpOnLostGenerationsAsync(connection, transaction, round);
                await GiveUpOnLostFightsAsync(connection, transaction, round);
            }
        }

        if (room.Phase == RoomPhase.Finished)
        {
            await LoadFinalResultsAsync(connection, transaction, room, state);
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

        // Their entry stays on record (see ApplyDepartures) but is out of the game. The database
        // already dropped their votes, and any vote cast for them — those voters vote again.
        Depart(round, leaving.Id);
        round.Votes.RemoveAll(v => v.VoterId == leaving.Id || v.TargetId == leaving.Id);

        if (room.InProgress && room.Players.Count < MinPlayersFor(state.Mode))
        {
            await ResetToLobbyAsync(connection, transaction, room, state);
            return;
        }

        await AdvanceIfCompleteAsync(connection, transaction, room, state);
    }

    // --- lobby --------------------------------------------------------

    public Task<GameResult> SetModeAsync(string connectionId, string mode) =>
        sessions.AsHostInLobby(connectionId, async (connection, transaction, room, _) =>
        {
            if (!Enum.TryParse<PrompterMode>(mode, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return GameResult.Fail("That is not a mode.");
            }

            StateOf(room).Mode = parsed;
            await repository.SaveModeAsync(connection, transaction, room.Code, parsed);
            return GameResult.Success(room);
        });

    public Task<GameResult> SetRoundsAsync(string connectionId, int rounds) =>
        sessions.AsHostInLobby(connectionId, async (connection, transaction, room, _) =>
        {
            if (rounds < MinRounds || rounds > MaxRounds)
            {
                return GameResult.Fail($"Pick between {MinRounds} and {MaxRounds} rounds.");
            }

            room.TotalRounds = rounds;
            await rooms.SaveRoomAsync(connection, transaction, room);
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
            var minimum = MinPlayersFor(StateOf(room).Mode);
            if (room.Players.Count < minimum)
            {
                return GameResult.Fail($"You need at least {minimum} players.");
            }

            if (room.Players.FirstOrDefault(p => !p.IsConnected) is { } away)
            {
                return GameResult.Fail($"{away.Name} is away. Wait for them or remove them.");
            }

            await BeginRoundAsync(connection, transaction, room, StateOf(room));
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    // --- creating -----------------------------------------------------

    /// <summary>
    /// The player's three answers. Also how they fix them after the writer turned the idea down:
    /// a failed idea is the one time answers can change.
    /// </summary>
    public Task<GameResult> SubmitAnswersAsync(string connectionId, string? answer1, string? answer2, string? answer3) =>
        sessions.InRoomAsync(connectionId, async (connection, transaction, room, me) =>
        {
            var state = StateOf(room);
            if (CreatingRound(room, state) is not { } round)
            {
                return GameResult.Fail("There is nothing to answer right now.");
            }

            var answers = new[] { answer1, answer2, answer3 }.Select(CleanAnswer).ToArray();
            if (answers.Select(PrompterAnswers.Problem).FirstOrDefault(p => p is not null) is { } problem)
            {
                return GameResult.Fail(problem);
            }

            var entry = round.EntryBy(me.Id);
            if (entry is null)
            {
                entry = new PrompterEntry
                {
                    Id = 0,
                    PlayerId = me.Id,
                    PlayerName = me.Name,
                    Answer1 = answers[0],
                    Answer2 = answers[1],
                    Answer3 = answers[2],
                    GenerationStartedAt = DateTimeOffset.UtcNow,
                };

                var id = await repository.InsertEntryAsync(connection, transaction, round.Id, entry);
                entry = CopyWithId(entry, id);
                round.Entries.Add(entry);
            }
            else if (entry.Status == EntryStatus.Failed && !entry.HasIdea)
            {
                entry.Answer1 = answers[0];
                entry.Answer2 = answers[1];
                entry.Answer3 = answers[2];
                StartGeneration(entry, GenerationKind.Full);
                await repository.SaveEntryAsync(connection, transaction, entry);
            }
            else
            {
                return GameResult.Fail("Your answers are already in.");
            }

            queue.Enqueue(new GenerationJob(room.Code, entry.Id, entry.Generation));
            return GameResult.Success(room);
        });

    /// <summary>Throw the idea away and get a new one from the same answers. Once only, and final.</summary>
    public Task<GameResult> RerollAsync(string connectionId) =>
        sessions.InRoomAsync(connectionId, async (connection, transaction, room, me) =>
        {
            var state = StateOf(room);
            if (CreatingRound(room, state)?.EntryBy(me.Id) is not { } entry)
            {
                return GameResult.Fail("There is nothing to reroll.");
            }

            if (entry.Locked)
            {
                return GameResult.Fail("You already locked that one in.");
            }

            if (entry.Rerolled)
            {
                return GameResult.Fail("You have used your reroll.");
            }

            if (entry.Status != EntryStatus.Ready || !entry.HasIdea)
            {
                return GameResult.Fail("Wait for your idea to finish first.");
            }

            entry.PreviousIdea = $"{entry.Title}: {entry.Description}";
            entry.Title = null;
            entry.Description = null;
            entry.ImagePrompt = null;
            entry.ImageId = null;
            entry.Rerolled = true;
            StartGeneration(entry, GenerationKind.Full);

            await repository.SaveEntryAsync(connection, transaction, entry);
            queue.Enqueue(new GenerationJob(room.Code, entry.Id, entry.Generation));
            return GameResult.Success(room);
        });

    /// <summary>
    /// Try again after a failure. Free — it never spends the reroll. Redoes the whole idea if that
    /// is what failed, or just the picture if the idea came through without one.
    /// </summary>
    public Task<GameResult> RetryAsync(string connectionId) =>
        sessions.InRoomAsync(connectionId, async (connection, transaction, room, me) =>
        {
            var state = StateOf(room);
            if (CreatingRound(room, state)?.EntryBy(me.Id) is not { } entry || entry.Locked)
            {
                return GameResult.Fail("There is nothing to retry.");
            }

            if (entry.Status == EntryStatus.Failed)
            {
                StartGeneration(entry, GenerationKind.Full);
            }
            else if (entry.ImageMissing)
            {
                StartGeneration(entry, GenerationKind.ImageOnly);
            }
            else
            {
                return GameResult.Fail("Nothing went wrong with that one.");
            }

            await repository.SaveEntryAsync(connection, transaction, entry);
            queue.Enqueue(new GenerationJob(room.Code, entry.Id, entry.Generation));
            return GameResult.Success(room);
        });

    public Task<GameResult> LockInAsync(string connectionId) =>
        sessions.InRoomAsync(connectionId, async (connection, transaction, room, me) =>
        {
            var state = StateOf(room);
            if (CreatingRound(room, state)?.EntryBy(me.Id) is not { } entry)
            {
                return GameResult.Fail("There is nothing to lock in.");
            }

            if (entry.Locked)
            {
                return GameResult.Fail("Already locked in.");
            }

            if (entry.Status != EntryStatus.Ready || !entry.HasIdea)
            {
                return GameResult.Fail("Wait for your idea to finish first.");
            }

            entry.Locked = true;
            await repository.SaveEntryAsync(connection, transaction, entry);

            await AdvanceIfCompleteAsync(connection, transaction, room, state);
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    // --- generation (called by the queue, outside any hub call) --------

    /// <summary>
    /// Copies out what the writer and illustrator need, if the job is still wanted. Taking the
    /// room lock here also means the job waits for the transaction that queued it to commit.
    /// </summary>
    public async Task<GenerationRequest?> BeginGenerationAsync(GenerationJob job)
    {
        if (job.Target != GenerationTarget.Entry)
        {
            return null;
        }

        GenerationRequest? request = null;

        await sessions.OnRoomAsync(job.RoomCode, (_, _, room) =>
        {
            var state = StateOf(room);
            if (PendingEntry(room, state, job) is { } entry)
            {
                var round = state.Round!;
                request = new GenerationRequest(
                    job,
                    entry.PendingKind,
                    round.ThemeTitle,
                    round.Questions,
                    entry.Answers,
                    entry.PreviousIdea,
                    entry.ImagePrompt);
            }

            return Task.FromResult(GameResult.Success(room));
        });

        return request;
    }

    /// <summary>
    /// Lands a finished generation. Returns the room to broadcast, or a failed result when the
    /// job went stale in the meantime (a newer attempt, the round moved on, the player left).
    /// </summary>
    public Task<GameResult> CompleteGenerationAsync(GenerationJob job, GenerationOutcome outcome) =>
        sessions.OnRoomAsync(job.RoomCode, async (connection, transaction, room) =>
        {
            var state = StateOf(room);
            if (PendingEntry(room, state, job) is not { } entry)
            {
                return GameResult.Fail("That generation is no longer wanted.");
            }

            if (entry.PendingKind == GenerationKind.Full)
            {
                if (outcome.Idea is not { } idea)
                {
                    entry.Status = EntryStatus.Failed;
                    entry.Failure = outcome.Failure ?? "Something went wrong. Try again.";
                    await repository.SaveEntryAsync(connection, transaction, entry);
                    return GameResult.Success(room);
                }

                entry.Title = idea.Title;
                entry.Description = idea.Description;
                entry.ImagePrompt = idea.ImagePrompt;
            }

            entry.Status = EntryStatus.Ready;

            if (outcome.Image is { } image)
            {
                var imageId = Guid.NewGuid();
                await repository.InsertImageAsync(connection, transaction, imageId, entry.Id, image.MimeType, image.Data);
                await repository.DeleteOtherImagesAsync(connection, transaction, entry.Id, imageId);
                entry.ImageId = imageId;
                entry.Failure = null;

                // A reroll is all-in: no second look, it goes straight into the lineup.
                if (entry.Rerolled)
                {
                    entry.Locked = true;
                }
            }
            else
            {
                entry.ImageId = null;
                entry.Failure = outcome.Failure ?? "The picture did not come out. Try again.";
            }

            await repository.SaveEntryAsync(connection, transaction, entry);
            await AdvanceIfCompleteAsync(connection, transaction, room, state);
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    // --- presenting and voting ----------------------------------------

    /// <summary>The presenter is done showing theirs. The host can do this for them.</summary>
    public Task<GameResult> NextPresentationAsync(string connectionId) =>
        sessions.InRoomAsync(connectionId, async (connection, transaction, room, me) =>
        {
            var state = StateOf(room);
            var round = state.Round;
            if (room.Phase != RoomPhase.Playing || round?.CurrentPresentation is not { } current)
            {
                return GameResult.Fail("Nobody is presenting right now.");
            }

            if (current.PlayerId != me.Id && !room.IsHost(me))
            {
                return GameResult.Fail("Only the presenter or the host can move on.");
            }

            if (!current.Shown && current.PlayerId == me.Id)
            {
                return GameResult.Fail("Show it to everyone first.");
            }

            await FinishPresentationAsync(connection, transaction, room, state, current);
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    /// <summary>The presenter takes their idea out from behind its intro card, for everyone at once.</summary>
    public Task<GameResult> ShowPresentationAsync(string connectionId) =>
        sessions.InRoomAsync(connectionId, async (connection, transaction, room, me) =>
        {
            var round = StateOf(room).Round;
            if (room.Phase != RoomPhase.Playing || round?.CurrentPresentation is not { } current)
            {
                return GameResult.Fail("Nobody is presenting right now.");
            }

            if (current.PlayerId != me.Id && !room.IsHost(me))
            {
                return GameResult.Fail("Only the presenter or the host can show it.");
            }

            if (current.Shown)
            {
                return GameResult.Fail("It is already on screen.");
            }

            current.Shown = true;
            await repository.SaveEntryAsync(connection, transaction, current);
            return GameResult.Success(room);
        });

    public Task<GameResult> SubmitVoteAsync(string connectionId, Guid targetId) =>
        sessions.InRoomAsync(connectionId, async (connection, transaction, room, me) =>
        {
            var state = StateOf(room);
            var round = state.Round;
            if (room.Phase != RoomPhase.Playing || round is null || round.Stage != PrompterStage.Voting)
            {
                return GameResult.Fail("There is nothing to vote on right now.");
            }

            if (round.VoteBy(me.Id) is not null)
            {
                return GameResult.Fail("Your vote is already in.");
            }

            if (targetId == me.Id)
            {
                return GameResult.Fail("You cannot vote for your own idea.");
            }

            if (round.VotableFor(me.Id).All(e => e.PlayerId != targetId))
            {
                return GameResult.Fail("That idea is not in the running.");
            }

            var id = await repository.InsertVoteAsync(connection, transaction, round.Id, me.Id, targetId);
            round.Votes.Add(new PrompterVote { Id = id, VoterId = me.Id, TargetId = targetId });

            await AdvanceIfCompleteAsync(connection, transaction, room, state);
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    /// <summary>
    /// The host's way past whatever the room is stuck on. While creating: lock in every finished
    /// idea and leave out anyone without one. While presenting: skip to the next presenter. While
    /// voting: close the vote, counting whoever has not voted as having sat it out.
    /// </summary>
    public Task<GameResult> HostSkipAsync(string connectionId) =>
        sessions.AsHost(connectionId, async (connection, transaction, room, _) =>
        {
            var state = StateOf(room);
            var round = state.Round;
            if (room.Phase != RoomPhase.Playing || round is null)
            {
                return GameResult.Fail("There is no round to move along.");
            }

            switch (round.Stage)
            {
                case PrompterStage.Creating:
                    foreach (var entry in round.Entries.Where(e => !e.Locked && e is { Status: EntryStatus.Ready, HasIdea: true }))
                    {
                        entry.Locked = true;
                        await repository.SaveEntryAsync(connection, transaction, entry);
                    }

                    await StartPresentingAsync(connection, transaction, room, state);
                    break;

                case PrompterStage.Presenting when round.CurrentPresentation is { } current:
                    await FinishPresentationAsync(connection, transaction, room, state, current);
                    break;

                case PrompterStage.Fighting:
                    // On the bracket overview, skipping just starts the round.
                    if (InOverview(round))
                    {
                        await PassOverviewAsync(connection, transaction, round);
                        break;
                    }

                    if (PrompterBracket.Current(round) is not { Decided: false } fight)
                    {
                        return GameResult.Fail("This fight is already decided. Move on to the next one.");
                    }

                    await CloseFightVoteAsync(connection, transaction, room, fight);
                    await AdvanceTournamentAsync(connection, transaction, room, state);
                    break;

                case PrompterStage.Voting:
                    foreach (var player in room.Players.Where(p => OwesVote(round, p.Id)))
                    {
                        var id = await repository.InsertVoteAsync(connection, transaction, round.Id, player.Id, null);
                        round.Votes.Add(new PrompterVote { Id = id, VoterId = player.Id, TargetId = null });
                    }

                    await AdvanceIfCompleteAsync(connection, transaction, room, state);
                    break;
            }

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
                // The leaderboard goes out with this same broadcast, so fetch it now.
                await LoadFinalResultsAsync(connection, transaction, room, state);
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
        PrompterState state)
    {
        room.CurrentRound++;

        var used = await repository.UsedThemesAsync(connection, transaction, room.Code);
        var theme = PrompterThemes.Pick(Random.Shared, used, state.Mode);
        var roundId = await repository.InsertRoundAsync(
            connection, transaction, room.Code, room.CurrentRound, theme, state.Mode);

        state.Round = new PrompterRound
        {
            Id = roundId,
            Number = room.CurrentRound,
            ThemeId = theme.Id,
            ThemeTitle = theme.Title,
            Questions = theme.Questions,
            Mode = state.Mode,
        };

        room.Phase = RoomPhase.Playing;
    }

    /// <summary>Moves creating → presenting → voting → reveal as soon as nobody owes anything.</summary>
    private async Task AdvanceIfCompleteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        PrompterState state)
    {
        var round = state.Round;
        if (room.Phase != RoomPhase.Playing || round is null)
        {
            return;
        }

        switch (round.Stage)
        {
            case PrompterStage.Creating:
                if (room.Players.All(p => round.EntryBy(p.Id) is { Locked: true }))
                {
                    await StartPresentingAsync(connection, transaction, room, state);
                }

                break;

            case PrompterStage.Presenting:
                // Whoever was on may have just left; with nobody left to show, move on.
                if (round.CurrentPresentation is null)
                {
                    if (round.Mode == PrompterMode.Tournament)
                    {
                        await StartFightingAsync(connection, transaction, room, state);
                    }
                    else
                    {
                        await StartVotingAsync(connection, transaction, room, state);
                    }
                }

                break;

            case PrompterStage.Fighting:
                await AdvanceTournamentAsync(connection, transaction, room, state);
                break;

            case PrompterStage.Voting:
                if (!room.Players.Any(p => OwesVote(round, p.Id)))
                {
                    await FinishRoundAsync(connection, transaction, room, round);
                }

                break;
        }
    }

    /// <summary>Shuffles the locked-in ideas into a running order. Anyone without one sits this round out.</summary>
    private async Task StartPresentingAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        PrompterState state)
    {
        var round = state.Round!;
        var lineup = round.Entries.Where(e => e.Locked).OrderBy(_ => Random.Shared.Next()).ToList();

        for (var i = 0; i < lineup.Count; i++)
        {
            lineup[i].PresentOrder = i;
            await repository.SaveEntryAsync(connection, transaction, lineup[i]);
        }

        round.Stage = PrompterStage.Presenting;
        await repository.SaveStageAsync(connection, transaction, round);
        await AdvanceIfCompleteAsync(connection, transaction, room, state);
    }

    private async Task FinishPresentationAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        PrompterState state,
        PrompterEntry current)
    {
        current.Presented = true;
        await repository.SaveEntryAsync(connection, transaction, current);
        await AdvanceIfCompleteAsync(connection, transaction, room, state);
    }

    private async Task StartVotingAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        PrompterState state)
    {
        var round = state.Round!;
        round.Stage = PrompterStage.Voting;
        await repository.SaveStageAsync(connection, transaction, round);

        // With nothing anyone can vote for — nobody locked in, or only one idea and it is the
        // voter's own — this falls straight through to the reveal.
        await AdvanceIfCompleteAsync(connection, transaction, room, state);
    }

    private async Task FinishRoundAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        PrompterRound round)
    {
        // The same function the reveal screen uses to explain the numbers.
        var outcome = PrompterScoring.Score(round);

        foreach (var (playerId, award) in outcome.Awards)
        {
            if (room.ById(playerId) is { } player)
            {
                player.Score += award;
                await rooms.SavePlayerAsync(connection, transaction, player);
            }
        }

        await repository.CompleteRoundAsync(connection, transaction, round.Id, outcome.Winner);
        room.Phase = RoomPhase.Reveal;
    }

    private async Task ResetToLobbyAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        PrompterState state)
    {
        await repository.DeleteRoundsAsync(connection, transaction, room.Code);

        foreach (var player in room.Players)
        {
            player.Score = 0;
            await rooms.SavePlayerAsync(connection, transaction, player);
        }

        state.Round = null;
        state.Tallies.Clear();
        state.Placements.Clear();
        room.CurrentRound = 0;
        room.Phase = RoomPhase.Lobby;
    }

    /// <summary>
    /// Anything still marked as generating long after it should have finished was lost — the
    /// server restarted mid-call, most likely. Settle it so the player gets a retry button
    /// instead of a spinner forever. A late result for it is discarded by the generation check.
    /// </summary>
    private async Task GiveUpOnLostGenerationsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        PrompterRound round)
    {
        var cutoff = DateTimeOffset.UtcNow - GenerationGiveUp;

        foreach (var entry in round.Entries.Where(e => e.Status == EntryStatus.Generating && e.GenerationStartedAt < cutoff))
        {
            if (entry.HasIdea)
            {
                entry.Status = EntryStatus.Ready;
                entry.Failure = "The picture never arrived. Try again.";
            }
            else
            {
                entry.Status = EntryStatus.Failed;
                entry.Failure = "That took too long and was lost. Try again.";
            }

            await repository.SaveEntryAsync(connection, transaction, entry);
        }
    }

    // --- helpers ------------------------------------------------------

    /// <summary>The round, if it is taking answers right now.</summary>
    private static PrompterRound? CreatingRound(Room room, PrompterState state) =>
        room.Phase == RoomPhase.Playing && state.Round is { Stage: PrompterStage.Creating } round ? round : null;

    /// <summary>The entry a job is for, if that job is still the one the entry is waiting on.</summary>
    private static PrompterEntry? PendingEntry(Room room, PrompterState state, GenerationJob job) =>
        CreatingRound(room, state)?.EntryById(job.Id) is { Status: EntryStatus.Generating } entry
        && entry.Generation == job.Generation
            ? entry
            : null;

    /// <summary>Someone the vote is still waiting on: no vote yet, and something they are allowed to vote for.</summary>
    public static bool OwesVote(PrompterRound round, Guid playerId) =>
        round.VoteBy(playerId) is null && round.VotableFor(playerId).Any();

    private static void StartGeneration(PrompterEntry entry, GenerationKind kind)
    {
        entry.Status = EntryStatus.Generating;
        entry.PendingKind = kind;
        entry.Generation++;
        entry.GenerationStartedAt = DateTimeOffset.UtcNow;
        entry.Failure = null;
    }

    private static string CleanAnswer(string? answer)
    {
        // Collapse runs of whitespace so the word count and the stored text agree.
        var words = (answer ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words);
    }

    private static PrompterEntry CopyWithId(PrompterEntry entry, long id) => new()
    {
        Id = id,
        PlayerId = entry.PlayerId,
        PlayerName = entry.PlayerName,
        Answer1 = entry.Answer1,
        Answer2 = entry.Answer2,
        Answer3 = entry.Answer3,
        Status = entry.Status,
        PendingKind = entry.PendingKind,
        Generation = entry.Generation,
        GenerationStartedAt = entry.GenerationStartedAt,
    };

    /// <summary>The Prompter state hydrated onto this room by <see cref="LoadStateAsync"/>.</summary>
    public static PrompterState StateOf(Room room) =>
        room.GameState as PrompterState
        ?? throw new InvalidOperationException($"Room {room.Code} has no prompter state loaded.");
}
