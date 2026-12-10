using DataAccess.Models;
using DataAccess.Rooms;
using Npgsql;

namespace DataAccess.Games.Prompter;

/// <summary>
/// Tournament mode. Creating and presenting are shared with FFA; after that the locked-in fighters
/// are seeded into a single-elimination bracket. Fights are shown one at a time: the AI writes and
/// paints each one, stopping just short of the finish, and the players not in it vote on the
/// winner. A tied vote goes to the AI's own pick. No points — just where everyone placed.
/// </summary>
public sealed partial class PrompterGameService
{
    // --- actions ------------------------------------------------------

    public Task<GameResult> SubmitFightVoteAsync(string connectionId, Guid pickId) =>
        sessions.InRoomAsync(connectionId, async (connection, transaction, room, me) =>
        {
            var state = StateOf(room);
            if (room.Phase != RoomPhase.Playing || state.Round is not { } round
                || PrompterBracket.Current(round) is not { } fight)
            {
                return GameResult.Fail("There is no fight to vote on right now.");
            }

            if (InOverview(round))
            {
                return GameResult.Fail("The fight has not started yet.");
            }

            if (fight.Involves(me.Id))
            {
                return GameResult.Fail("You are in this fight — the room decides.");
            }

            if (!OwesFightVote(fight, me.Id))
            {
                return GameResult.Fail(fight.Decided ? "This fight is already decided." : "You cannot vote on this fight right now.");
            }

            if (pickId != fight.FighterA && pickId != fight.FighterB)
            {
                return GameResult.Fail("They are not in this fight.");
            }

            var id = await repository.InsertMatchVoteAsync(connection, transaction, fight.Id, me.Id, pickId);
            fight.Votes.Add(new PrompterMatchVote { Id = id, VoterId = me.Id, PickId = pickId });

            await AdvanceTournamentAsync(connection, transaction, room, state);
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    /// <summary>The host moves on from a decided fight's result to the next fight.</summary>
    public Task<GameResult> NextFightAsync(string connectionId) =>
        sessions.AsHost(connectionId, async (connection, transaction, room, _) =>
        {
            var state = StateOf(room);
            if (room.Phase != RoomPhase.Playing || state.Round is not { } round
                || PrompterBracket.Current(round) is not { } fight)
            {
                return GameResult.Fail("There is no fight to move on from.");
            }

            if (!fight.Decided)
            {
                return GameResult.Fail("This fight is not decided yet.");
            }

            fight.Closed = true;
            await repository.SaveMatchAsync(connection, transaction, fight);

            await AdvanceTournamentAsync(connection, transaction, room, state);
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    /// <summary>Host: off the bracket overview and into the round's first fight.</summary>
    public Task<GameResult> StartBracketRoundAsync(string connectionId) =>
        sessions.AsHost(connectionId, async (connection, transaction, room, _) =>
        {
            var state = StateOf(room);
            if (room.Phase != RoomPhase.Playing || state.Round is not { } round || !InOverview(round))
            {
                return GameResult.Fail("There is no bracket to move on from.");
            }

            await PassOverviewAsync(connection, transaction, round);
            return GameResult.Success(room);
        });

    /// <summary>
    /// The room is looking at the bracket: the next fight opens a bracket round the host has not
    /// started yet. Its fight is already being written behind the scenes, but stays off screen.
    /// </summary>
    public static bool InOverview(PrompterRound round) =>
        round.Stage == PrompterStage.Fighting
        && PrompterBracket.Current(round) is { } next
        && next.BracketRound > round.BracketShown;

    private async Task PassOverviewAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, PrompterRound round)
    {
        round.BracketShown = PrompterBracket.Current(round)!.BracketRound;
        await repository.SaveBracketShownAsync(connection, transaction, round);
    }

    /// <summary>Have the AI write a fight again after it failed. Host only — nobody else is stuck on it.</summary>
    public Task<GameResult> RetryFightAsync(string connectionId) =>
        sessions.AsHost(connectionId, async (connection, transaction, room, _) =>
        {
            var state = StateOf(room);
            if (room.Phase != RoomPhase.Playing || state.Round is not { } round
                || PrompterBracket.Current(round) is not { Status: EntryStatus.Failed, Decided: false } fight)
            {
                return GameResult.Fail("There is no failed fight to retry.");
            }

            StartFightGeneration(fight);
            await repository.SaveMatchAsync(connection, transaction, fight);
            queue.Enqueue(new GenerationJob(room.Code, fight.Id, fight.Generation, GenerationTarget.Fight));
            return GameResult.Success(room);
        });

    // --- generation ---------------------------------------------------

    /// <summary>Copies out both fighters for the writer, if the fight is still waiting on this job.</summary>
    public async Task<FightRequest?> BeginFightAsync(GenerationJob job)
    {
        FightRequest? request = null;

        await sessions.OnRoomAsync(job.RoomCode, (_, _, room) =>
        {
            var state = StateOf(room);
            if (PendingFight(room, state, job) is { FighterA: { } a, FighterB: { } b } fight
                && Brief(room, state.Round!, a) is { } briefA
                && Brief(room, state.Round!, b) is { } briefB)
            {
                var round = state.Round!;
                var stage = PrompterBracket.RoundName(
                    fight.BracketRound, PrompterBracket.Rounds(round.Seeds.Count), fight.Kind);
                request = new FightRequest(job, round.ThemeTitle, stage, briefA, briefB);
            }

            return Task.FromResult(GameResult.Success(room));
        });

        return request;
    }

    public Task<GameResult> CompleteFightAsync(GenerationJob job, FightOutcome outcome) =>
        sessions.OnRoomAsync(job.RoomCode, async (connection, transaction, room) =>
        {
            var state = StateOf(room);
            if (PendingFight(room, state, job) is not { } fight)
            {
                return GameResult.Fail("That fight is no longer wanted.");
            }

            if (outcome.Fight is not { } written)
            {
                fight.Status = EntryStatus.Failed;
                fight.Failure = outcome.Failure ?? "The fight could not be written. Try again.";
                await repository.SaveMatchAsync(connection, transaction, fight);
                return GameResult.Success(room);
            }

            fight.Status = EntryStatus.Ready;
            fight.Title = written.Title;
            fight.Story = written.Story;
            fight.ImagePrompt = written.ImagePrompt;
            fight.AiPick = written.AiPick == fight.FighterA || written.AiPick == fight.FighterB ? written.AiPick : null;
            fight.Verdict = written.Verdict;
            fight.Failure = null;

            if (outcome.Image is { } image)
            {
                var imageId = Guid.NewGuid();
                await repository.InsertMatchImageAsync(connection, transaction, imageId, fight.Id, image.MimeType, image.Data);
                fight.ImageId = imageId;
            }

            await repository.SaveMatchAsync(connection, transaction, fight);
            await AdvanceTournamentAsync(connection, transaction, room, state);
            await rooms.SaveRoomAsync(connection, transaction, room);
            return GameResult.Success(room);
        });

    // --- bracket mechanics --------------------------------------------

    /// <summary>Seeds every locked-in fighter into the bracket at random and opens the first round.</summary>
    private async Task StartFightingAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        PrompterState state)
    {
        var round = state.Round!;
        var fighters = round.Entries
            .Where(e => e.Locked)
            .Select(e => e.PlayerId)
            .OrderBy(_ => Random.Shared.Next())
            .ToList();

        var seeds = PrompterBracket.Seed(fighters);
        await repository.InsertSeedsAsync(connection, transaction, round.Id, seeds);
        round.Seeds.Clear();
        round.Seeds.AddRange(seeds);

        round.Stage = PrompterStage.Fighting;
        await repository.SaveStageAsync(connection, transaction, round);
        await AdvanceTournamentAsync(connection, transaction, room, state);
    }

    /// <summary>
    /// Brings the bracket up to date: opens every fight whose two fighters are now known (and sets
    /// the writer on it straight away, so later fights are ready by the time they come up), waves
    /// through any fight a player walked out of, decides the fight on screen once its vote is in,
    /// and ends the tournament once the champion is known.
    /// </summary>
    private async Task AdvanceTournamentAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        PrompterState state)
    {
        var round = state.Round!;
        if (room.Phase != RoomPhase.Playing || round.Stage != PrompterStage.Fighting)
        {
            return;
        }

        while (true)
        {
            await OpenReadyFightsAsync(connection, transaction, room, round);

            var fight = PrompterBracket.Current(round);
            if (fight is null)
            {
                var rounds = PrompterBracket.Rounds(round.Seeds.Count);
                if (PrompterBracket.WinnerOf(round, rounds, 0).Known)
                {
                    await FinishTournamentAsync(connection, transaction, room, round);
                }

                return;
            }

            // A fighter walked out: the other goes through without a fight on screen.
            if (!fight.Decided && (fight.FighterA is null || fight.FighterB is null))
            {
                fight.Decided = true;
                fight.WinnerId = fight.FighterA ?? fight.FighterB;
                fight.Closed = true;
                await repository.SaveMatchAsync(connection, transaction, fight);
                continue;
            }

            // With nobody outside the fight to vote (a two-player game), the AI judges — but only
            // when the host reveals it, so the story gets read before the result is out.
            if (!fight.Decided
                && fight.Status == EntryStatus.Ready
                && HasVoters(room, fight)
                && !room.Players.Any(p => OwesFightVote(fight, p.Id)))
            {
                Decide(fight);
                await repository.SaveMatchAsync(connection, transaction, fight);
            }

            // A decided fight stays on screen until the host moves on.
            return;
        }
    }

    private async Task OpenReadyFightsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        PrompterRound round)
    {
        var rounds = PrompterBracket.Rounds(round.Seeds.Count);

        for (var bracketRound = 1; bracketRound <= rounds; bracketRound++)
        {
            var slots = round.Seeds.Count >> bracketRound;
            for (var slot = 0; slot < slots; slot++)
            {
                if (PrompterBracket.Find(round, bracketRound, slot, MatchKind.Bracket) is not null)
                {
                    continue;
                }

                var (a, b) = PrompterBracket.FightersOf(round, bracketRound, slot);
                if (a is { Known: true, Player: { } fighterA } && b is { Known: true, Player: { } fighterB })
                {
                    await OpenFightAsync(connection, transaction, room, round, bracketRound, slot, MatchKind.Bracket, fighterA, fighterB);
                }
            }
        }

        if (PrompterBracket.ThirdPlaceFighters(round) is var (thirdA, thirdB)
            && PrompterBracket.Find(round, rounds, 0, MatchKind.ThirdPlace) is null)
        {
            await OpenFightAsync(connection, transaction, room, round, rounds, 0, MatchKind.ThirdPlace, thirdA, thirdB);
        }
    }

    private async Task OpenFightAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        PrompterRound round,
        int bracketRound,
        int slot,
        MatchKind kind,
        Guid fighterA,
        Guid fighterB)
    {
        var fight = new PrompterMatch
        {
            Id = 0,
            BracketRound = bracketRound,
            Slot = slot,
            Kind = kind,
            FighterA = fighterA,
            FighterB = fighterB,
            GenerationStartedAt = DateTimeOffset.UtcNow,
        };

        var id = await repository.InsertMatchAsync(connection, transaction, round.Id, fight);
        var stored = new PrompterMatch
        {
            Id = id,
            BracketRound = bracketRound,
            Slot = slot,
            Kind = kind,
            FighterA = fighterA,
            FighterB = fighterB,
            GenerationStartedAt = fight.GenerationStartedAt,
        };

        round.Matches.Add(stored);
        queue.Enqueue(new GenerationJob(room.Code, id, stored.Generation, GenerationTarget.Fight));
    }

    /// <summary>The host closes the vote on the fight on screen: whoever has not voted sits it out.</summary>
    private async Task CloseFightVoteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        PrompterMatch fight)
    {
        foreach (var player in room.Players.Where(p => OwesFightVote(fight, p.Id)))
        {
            var id = await repository.InsertMatchVoteAsync(connection, transaction, fight.Id, player.Id, null);
            fight.Votes.Add(new PrompterMatchVote { Id = id, VoterId = player.Id, PickId = null });
        }

        Decide(fight);
        await repository.SaveMatchAsync(connection, transaction, fight);
    }

    /// <summary>
    /// The room's majority wins. A tie — including nobody voting — goes to the AI's pick, and if
    /// the fight never got written so there is no pick, a coin decides.
    /// </summary>
    private static void Decide(PrompterMatch fight)
    {
        var votesA = fight.VotesFor(fight.FighterA);
        var votesB = fight.VotesFor(fight.FighterB);

        fight.WinnerId = votesA > votesB ? fight.FighterA
            : votesB > votesA ? fight.FighterB
            : fight.AiPick ?? (Random.Shared.Next(2) == 0 ? fight.FighterA : fight.FighterB);
        fight.Decided = true;
    }

    private async Task FinishTournamentAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        PrompterRound round)
    {
        var placements = PrompterBracket.Placements(round);
        await repository.SavePlacementsAsync(connection, transaction, round.Id, placements);

        round.Placements.Clear();
        foreach (var (playerId, place) in placements)
        {
            round.Placements[playerId] = place;
        }

        var champion = placements.FirstOrDefault(p => p.Value == 1).Key;
        await repository.CompleteRoundAsync(
            connection,
            transaction,
            round.Id,
            champion == Guid.Empty ? null : champion,
            room.ById(champion)?.Name);
        room.Phase = RoomPhase.Reveal;
    }

    /// <summary>Mirrors the database's set-null on a departed player, so the bracket reads them as a walkover.</summary>
    /// <summary>
    /// The record keeps everyone who ever played the round; the game in progress does not. Takes
    /// anyone no longer in the room out of play — as if they had just left — without touching the
    /// stored record, which the gallery reads once the game is over.
    /// </summary>
    private static void ApplyDepartures(Room room, PrompterRound round)
    {
        var gone = round.Entries.Select(e => e.PlayerId)
            .Concat(round.Seeds.OfType<Guid>())
            .Where(id => room.ById(id) is null)
            .Distinct()
            .ToList();

        foreach (var id in gone)
        {
            Depart(round, id);
        }
    }

    /// <summary>Out of play: their entry moves to the departed, and the bracket forgets them.</summary>
    private static void Depart(PrompterRound round, Guid playerId)
    {
        foreach (var entry in round.Entries.Where(e => e.PlayerId == playerId).ToList())
        {
            round.Entries.Remove(entry);
            round.Departed.Add(entry);
        }

        ForgetInBracket(round, playerId);
    }

    private static void ForgetInBracket(PrompterRound round, Guid playerId)
    {
        for (var i = 0; i < round.Seeds.Count; i++)
        {
            if (round.Seeds[i] == playerId)
            {
                round.Seeds[i] = null;
            }
        }

        foreach (var fight in round.Matches)
        {
            if (fight.FighterA == playerId) fight.FighterA = null;
            if (fight.FighterB == playerId) fight.FighterB = null;
            if (fight.AiPick == playerId) fight.AiPick = null;
            if (fight.WinnerId == playerId) fight.WinnerId = null;
            fight.Votes.RemoveAll(v => v.VoterId == playerId || v.PickId == playerId);
        }

        round.Placements.Remove(playerId);
    }

    /// <summary>Same as for entries: a fight stuck generating long past any timeout was lost.</summary>
    private async Task GiveUpOnLostFightsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        PrompterRound round)
    {
        var cutoff = DateTimeOffset.UtcNow - GenerationGiveUp;

        foreach (var fight in round.Matches.Where(m => m.Status == EntryStatus.Generating && m.GenerationStartedAt < cutoff))
        {
            fight.Status = EntryStatus.Failed;
            fight.Failure = "That fight took too long and was lost. Try again.";
            await repository.SaveMatchAsync(connection, transaction, fight);
        }
    }

    private async Task LoadFinalResultsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        PrompterState state)
    {
        state.Tallies.Clear();
        state.Placements.Clear();
        state.Champions.Clear();
        state.Champions.AddRange(await repository.LoadChampionsAsync(connection, transaction, room.Code));

        state.History.Clear();
        for (var number = 1; number <= Math.Min(room.CurrentRound, room.TotalRounds); number++)
        {
            // Straight from the record, never the live round: that one has anyone who left taken
            // out of play, and the gallery is for everyone.
            var past = await repository.LoadRoundAsync(connection, transaction, room.Code, number);
            if (past is not null)
            {
                state.History.Add(past);
            }
        }
        state.Tallies.AddRange(await repository.LoadTalliesAsync(connection, transaction, room.Code));
        state.Placements.AddRange(await repository.LoadAllPlacementsAsync(connection, transaction, room.Code));
    }

    // --- helpers ------------------------------------------------------

    /// <summary>
    /// Someone the fight on screen is still waiting on: a player not in it, who has not voted,
    /// once there is something to vote on.
    /// </summary>
    private static bool HasVoters(Room room, PrompterMatch fight) =>
        room.Players.Any(p => !fight.Involves(p.Id));

    public static bool OwesFightVote(PrompterMatch fight, Guid playerId) =>
        !fight.Decided
        && fight.Status == EntryStatus.Ready
        && fight is { FighterA: not null, FighterB: not null }
        && !fight.Involves(playerId)
        && fight.VoteBy(playerId) is null;

    private static PrompterMatch? PendingFight(Room room, PrompterState state, GenerationJob job) =>
        room.Phase == RoomPhase.Playing
        && state.Round is { Stage: PrompterStage.Fighting } round
        && round.MatchById(job.Id) is { Status: EntryStatus.Generating, Decided: false } fight
        && fight.Generation == job.Generation
            ? fight
            : null;

    private static FighterBrief? Brief(Room room, PrompterRound round, Guid playerId) =>
        round.EntryBy(playerId) is { Title: { } title, Description: { } description } entry
            ? new FighterBrief(playerId, room.ById(playerId)?.Name ?? "A fighter", title, description, entry.Answers)
            : null;

    private static void StartFightGeneration(PrompterMatch fight)
    {
        fight.Status = EntryStatus.Generating;
        fight.Generation++;
        fight.GenerationStartedAt = DateTimeOffset.UtcNow;
        fight.Failure = null;
    }
}
