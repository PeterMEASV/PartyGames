using DataAccess;
using DataAccess.Games.Impostor;
using DataAccess.Models;

namespace API.Games.Impostor;

/// <summary>A prompt pack and whether this room has it switched on.</summary>
public sealed record PackDto(string Id, string Name, string Description, int Count, bool Enabled);

public sealed record PlayerDto(
    Guid Id,
    string Name,
    bool IsYou,
    bool IsHost,
    bool IsConnected,
    int Score,
    // Whether they have done what the current stage is waiting on them for. Null outside a round.
    bool? Done);

public sealed record AnswerDto(Guid PlayerId, string PlayerName, bool IsYou, string? Text, bool Skipped);

public sealed record VoteDto(Guid VoterId, string VoterName, Guid? SuspectId, string? SuspectName, bool Skipped);

public sealed record AwardDto(Guid PlayerId, string PlayerName, bool IsYou, int Points, string Reason);

public sealed record RoundDto(
    int Number,
    // Null for exactly one person, for exactly one stage: the impostor while answering.
    string? Prompt,
    string PackName,
    // 'Answering' | 'Voting'
    string Stage,
    // Only ever true in the impostor's own payload. Nobody else is told who it is until the reveal.
    bool YouAreImpostor,
    // What shape the answer takes — all the impostor gets to go on. The format drives which
    // input the client offers: a digits-only box, an emoji picker, a list of names, or free text.
    string AnswerFormat,
    int EmojiCount,
    string AnswerHint,
    string AnswerPlaceholder,
    // What this player's screen should be doing — see RoundStatus.
    string YourStatus,
    int AnswersIn,
    int AnswersExpected,
    int VotesIn,
    int VotesExpected,
    IReadOnlyList<string> AwaitingAbsent,
    // Everyone's answers, from the voting stage onward. Null while answering.
    IReadOnlyList<AnswerDto>? Answers,
    // Reveal only.
    Guid? ImpostorId,
    string? ImpostorName,
    bool? Caught,
    bool Voided,
    IReadOnlyList<VoteDto>? Votes,
    IReadOnlyList<AwardDto>? Awards);

public sealed record LeaderboardEntryDto(
    int Rank,
    string Name,
    int Score,
    bool IsYou,
    int TimesImpostor,
    int TimesSpotted);

public sealed record RoomStateDto(
    string Code,
    string Game,
    string Phase,
    int TotalRounds,
    IReadOnlyList<PackDto> Packs,
    int CurrentRound,
    bool YouAreHost,
    Guid YourId,
    int MinPlayers,
    int MaxPlayers,
    int MinRounds,
    int MaxRounds,
    IReadOnlyList<PlayerDto> Players,
    RoundDto? Round,
    IReadOnlyList<LeaderboardEntryDto>? Leaderboard);

/// <summary>The strings in <see cref="RoundDto.YourStatus"/>. Mirrored in the client's types.</summary>
public static class RoundStatus
{
    public const string NeedsAnswer = "NeedsAnswer";
    public const string WaitingForAnswers = "WaitingForAnswers";
    public const string NeedsVote = "NeedsVote";
    public const string WaitingForVotes = "WaitingForVotes";
    public const string Revealed = "Revealed";
    public const string Voided = "Voided";
}

public static class ImpostorStateMapper
{
    /// <summary>
    /// One player's view of the room.
    ///
    /// The whole game rests on two things being filtered here and nowhere else:
    /// the prompt is withheld from the impostor while answers are being written, and the
    /// impostor's identity is withheld from everyone until the reveal.
    /// </summary>
    public static RoomStateDto For(Room room, string connectionId)
    {
        var me = room.ByConnection(connectionId)
                 ?? throw new InvalidOperationException("Mapping a room for a connection that is not in it.");

        var state = ImpostorGameService.StateOf(room);
        var round = state.Round;
        var revealed = room.Phase is RoomPhase.Reveal or RoomPhase.Finished;

        var players = room.Players
            .Select(p => new PlayerDto(
                p.Id,
                p.Name,
                IsYou: p.Id == me.Id,
                IsHost: room.IsHost(p),
                IsConnected: p.IsConnected,
                p.Score,
                Done: round is null ? null : IsDone(round, p.Id)))
            .ToList();

        var packs = ImpostorPacks.All
            .Select(p => new PackDto(
                p.Id,
                p.Name,
                p.Description,
                ImpostorPrompts.CountIn(p.Id),
                state.EnabledPacks.Contains(p.Id)))
            .ToList();

        return new RoomStateDto(
            room.Code,
            room.Game,
            room.Phase.ToString(),
            room.TotalRounds,
            packs,
            room.CurrentRound,
            YouAreHost: room.IsHost(me),
            YourId: me.Id,
            ImpostorGameService.MinPlayers,
            Room.MaxPlayers,
            Room.MinRounds,
            Room.MaxRounds,
            players,
            round is null ? null : MapRound(room, state, round, me, revealed),
            room.Phase == RoomPhase.Finished ? Leaderboard(room, state, me) : null);
    }

    private static bool IsDone(ImpostorRound round, Guid playerId) =>
        round.Stage == ImpostorStage.Answering
            ? round.AnswerBy(playerId) is not null
            : round.VoteBy(playerId) is not null;

    private static RoundDto MapRound(Room room, ImpostorState state, ImpostorRound round, Player me, bool revealed)
    {
        var youAreImpostor = round.IsImpostor(me.Id);

        // The one filter the whole game depends on. The impostor gets the question back as soon
        // as voting starts, so they can argue their corner like everyone else.
        var hidePrompt = youAreImpostor && !revealed && round.Stage == ImpostorStage.Answering;

        string status;
        if (round.Voided)
        {
            status = RoundStatus.Voided;
        }
        else if (revealed)
        {
            status = RoundStatus.Revealed;
        }
        else if (round.Stage == ImpostorStage.Answering)
        {
            status = round.AnswerBy(me.Id) is null ? RoundStatus.NeedsAnswer : RoundStatus.WaitingForAnswers;
        }
        else
        {
            status = round.VoteBy(me.Id) is null ? RoundStatus.NeedsVote : RoundStatus.WaitingForVotes;
        }

        var awaitingAbsent = room.Players
            .Where(p => !p.IsConnected && !IsDone(round, p.Id))
            .Select(p => p.Name)
            .ToList();

        // Answers stay private until everyone has written one; then they all land at once.
        var showAnswers = round.Stage == ImpostorStage.Voting || revealed;
        var answers = showAnswers
            ? round.Answers
                .Select(a => new AnswerDto(
                    a.PlayerId,
                    room.ById(a.PlayerId)?.Name ?? "Someone who left",
                    IsYou: a.PlayerId == me.Id,
                    a.Text,
                    a.Skipped))
                .OrderBy(a => a.PlayerName, StringComparer.CurrentCultureIgnoreCase)
                .ToList()
            : null;

        var outcome = revealed ? ImpostorScoring.Score(room, round) : null;

        return new RoundDto(
            round.Number,
            Prompt: hidePrompt ? null : round.PromptText,
            PackName: ImpostorPacks.All.FirstOrDefault(p => p.Id == round.PromptPack)?.Name ?? round.PromptPack,
            Stage: round.Stage.ToString(),
            YouAreImpostor: youAreImpostor,
            AnswerFormat: round.Format.ToString(),
            EmojiCount: round.EmojiCount,
            AnswerHint: round.AnswerHint,
            AnswerPlaceholder: ImpostorPrompts.Placeholder(round.Format, round.EmojiCount),
            YourStatus: status,
            AnswersIn: round.Answers.Count,
            AnswersExpected: room.Players.Count,
            VotesIn: round.Votes.Count,
            VotesExpected: room.Players.Count,
            AwaitingAbsent: awaitingAbsent,
            Answers: answers,
            ImpostorId: revealed ? round.ImpostorId : null,
            ImpostorName: revealed ? room.ById(round.ImpostorId)?.Name ?? "Someone who left" : null,
            Caught: revealed ? outcome!.Caught : null,
            Voided: round.Voided,
            Votes: revealed ? MapVotes(room, round) : null,
            Awards: revealed ? MapAwards(room, round, me, outcome!) : null);
    }

    private static IReadOnlyList<VoteDto> MapVotes(Room room, ImpostorRound round) =>
        round.Votes
            .Select(v => new VoteDto(
                v.VoterId,
                room.ById(v.VoterId)?.Name ?? "Someone who left",
                v.SuspectId,
                v.SuspectId is null ? null : room.ById(v.SuspectId)?.Name ?? "Someone who left",
                v.Skipped))
            .OrderBy(v => v.VoterName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private static IReadOnlyList<AwardDto> MapAwards(Room room, ImpostorRound round, Player me, RoundOutcome outcome)
    {
        var awards = new List<AwardDto>();

        foreach (var player in room.Players)
        {
            var points = outcome.Awards.GetValueOrDefault(player.Id);
            var isImpostor = round.IsImpostor(player.Id);

            var reason = isImpostor
                ? outcome.Caught
                    ? "Caught"
                    : outcome.FooledCount > 0
                        ? $"Got away with it, fooled {outcome.FooledCount}"
                        : "Got away with it"
                : points > 0
                    ? "Spotted the impostor"
                    : round.VoteBy(player.Id) is { Skipped: true }
                        ? "Was away"
                        : "Pointed at the wrong person";

            awards.Add(new AwardDto(player.Id, player.Name, player.Id == me.Id, points, reason));
        }

        return awards.OrderByDescending(a => a.Points).ThenBy(a => a.PlayerName).ToList();
    }

    private static IReadOnlyList<LeaderboardEntryDto> Leaderboard(Room room, ImpostorState state, Player me)
    {
        var tallies = state.Tallies.ToDictionary(t => t.PlayerId);
        var result = new List<LeaderboardEntryDto>();
        var rank = 0;
        int? previousScore = null;

        foreach (var player in room.Players.OrderByDescending(p => p.Score).ThenBy(p => p.Seat))
        {
            if (player.Score != previousScore)
            {
                rank = result.Count + 1;
                previousScore = player.Score;
            }

            var tally = tallies.GetValueOrDefault(player.Id);
            result.Add(new LeaderboardEntryDto(
                rank,
                player.Name,
                player.Score,
                player.Id == me.Id,
                tally?.TimesImpostor ?? 0,
                tally?.TimesSpotted ?? 0));
        }

        return result;
    }
}
