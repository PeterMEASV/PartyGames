using DataAccess.Games.Prompter;
using DataAccess.Models;

namespace API.Games.Prompter;

public sealed record PlayerDto(
    Guid Id,
    string Name,
    bool IsYou,
    bool IsHost,
    bool IsConnected,
    int Score,
    // Whether they have done what the current stage is waiting on them for. Null outside a round.
    bool? Done);

/// <summary>An idea as the room sees it once it has gone up on screen.</summary>
public sealed record IdeaDto(
    Guid PlayerId,
    string PlayerName,
    bool IsYou,
    IReadOnlyList<string> Answers,
    string Title,
    string Description,
    // Relative to the API: /api/prompter/images/{id}. Null when the picture never came out.
    string? ImageUrl,
    bool Rerolled);

/// <summary>Your own entry while creating. Nobody else gets any of this until it is presented.</summary>
public sealed record MyEntryDto(
    IReadOnlyList<string> Answers,
    // 'Generating' | 'Ready' | 'Failed'
    string Status,
    // While generating: 'Full' (a new idea) or 'ImageOnly' (just the picture again).
    string PendingKind,
    string? Title,
    string? Description,
    string? ImageUrl,
    string? Failure,
    bool Rerolled,
    bool Locked,
    bool CanReroll,
    bool CanRetry,
    // Only after the writer turned the idea down: the one time answers can change.
    bool CanEditAnswers,
    bool CanLockIn);

public sealed record ResultDto(
    Guid PlayerId,
    string PlayerName,
    bool IsYou,
    string Title,
    string? ImageUrl,
    int Votes,
    int Points,
    bool IsWinner,
    IReadOnlyList<string> VotedBy);

public sealed record PresenterIntroDto(Guid PlayerId, string PlayerName, bool IsYou, bool Shown);

public sealed record RoundDto(
    int Number,
    // 'Ffa' | 'Tournament' — the mode this round started in.
    string Mode,
    string Theme,
    IReadOnlyList<string> Questions,
    // 'Creating' | 'Presenting' | 'Voting' | 'Fighting'
    string Stage,
    // What this player's screen should be doing — see RoundStatus.
    string YourStatus,
    MyEntryDto? YourEntry,
    int LockedIn,
    int Players,
    // Presenting: who is on, and where we are in the running order. The idea itself (Presenter)
    // only once they have taken it out from behind the intro card; until then, just who.
    PresenterIntroDto? PresenterIntro,
    IdeaDto? Presenter,
    int PresenterNumber,
    int PresenterCount,
    // Voting and after: every idea in the running, in presentation order.
    IReadOnlyList<IdeaDto>? Ideas,
    Guid? YourVote,
    int VotesIn,
    int VotesExpected,
    IReadOnlyList<string> AwaitingAbsent,
    // Reveal only, best first.
    IReadOnlyList<ResultDto>? Results,
    // Reveal only. Null on a tie at the top or with no votes at all.
    string? WinnerName,
    // Tournament, once the fighting starts (never earlier: it names every fighter).
    TournamentDto? Tournament);

public sealed record LeaderboardEntryDto(int Rank, string Name, int Score, bool IsYou, int VotesReceived, int RoundsWon);

public sealed record RoomStateDto(
    string Code,
    string Game,
    // 'Ffa' | 'Tournament'
    string Mode,
    string Phase,
    int TotalRounds,
    int CurrentRound,
    bool YouAreHost,
    Guid YourId,
    int MinPlayers,
    int MaxPlayers,
    int MinRounds,
    int MaxRounds,
    int MaxAnswerWords,
    int MaxAnswerLength,
    int MaxWordLength,
    int PointsPerVote,
    int WinnerBonus,
    IReadOnlyList<PlayerDto> Players,
    RoundDto? Round,
    // FFA, finished only.
    IReadOnlyList<LeaderboardEntryDto>? Leaderboard,
    // Tournament, finished only.
    IReadOnlyList<MedalEntryDto>? Medals,
    IReadOnlyList<ChampionDto>? Champions,
    // Finished only: every round of the game, for looking back at everything that was made.
    IReadOnlyList<GalleryRoundDto>? Gallery);

/// <summary>
/// One round, looked back on. FFA: every idea that went up on screen. Tournament: the bracket,
/// with every fight to open (TournamentDto.Recaps), and every fighter.
/// </summary>
public sealed record GalleryRoundDto(int Number, string Mode, string Theme, IReadOnlyList<IdeaDto> Ideas, TournamentDto? Tournament);

/// <summary>The strings in <see cref="RoundDto.YourStatus"/>. Mirrored in the client's types.</summary>
public static class RoundStatus
{
    public const string NeedsAnswers = "NeedsAnswers";
    public const string Generating = "Generating";
    public const string Reviewing = "Reviewing";
    public const string Failed = "Failed";
    public const string LockedIn = "LockedIn";
    public const string Presenting = "Presenting";
    public const string Watching = "Watching";
    public const string NeedsVote = "NeedsVote";
    public const string Voted = "Voted";
    public const string NothingToVoteFor = "NothingToVoteFor";
    // Tournament: the fight on screen says the rest — see TournamentDto.Fight.
    public const string Fighting = "Fighting";
    public const string Revealed = "Revealed";
}

public static class PrompterStateMapper
{
    public const string ImageRoute = "/api/prompter/images";

    /// <summary>
    /// One player's view of the room.
    ///
    /// The thing filtered here and nowhere else: an idea stays with its owner until it goes up on
    /// screen. While creating, others learn only whether you are done — not your answers, not
    /// your idea, not your picture. While presenting, only ideas already shown, plus the one on now.
    /// </summary>
    public static RoomStateDto For(Room room, string connectionId)
    {
        var me = room.ByConnection(connectionId)
                 ?? throw new InvalidOperationException("Mapping a room for a connection that is not in it.");

        var state = PrompterGameService.StateOf(room);
        var round = state.Round;

        var players = room.Players
            .Select(p => new PlayerDto(
                p.Id,
                p.Name,
                IsYou: p.Id == me.Id,
                IsHost: room.IsHost(p),
                IsConnected: p.IsConnected,
                p.Score,
                Done: round is null || room.Phase != RoomPhase.Playing ? null : IsDone(round, p.Id)))
            .ToList();

        var finished = room.Phase == RoomPhase.Finished;
        var tournament = state.Mode == PrompterMode.Tournament;

        return new RoomStateDto(
            room.Code,
            room.Game,
            state.Mode.ToString(),
            room.Phase.ToString(),
            room.TotalRounds,
            room.CurrentRound,
            YouAreHost: room.IsHost(me),
            YourId: me.Id,
            PrompterGameService.MinPlayersFor(state.Mode),
            Room.MaxPlayers,
            PrompterGameService.MinRounds,
            PrompterGameService.MaxRounds,
            PrompterAnswers.MaxWords,
            PrompterAnswers.MaxLength,
            PrompterAnswers.MaxWordLength,
            PrompterScoring.PerVote,
            PrompterScoring.WinnerBonus,
            players,
            round is null ? null : MapRound(room, round, me),
            finished && !tournament ? Leaderboard(room, state, me) : null,
            finished && tournament ? PrompterTournamentMapper.MedalTable(room, state, me) : null,
            finished && tournament ? PrompterTournamentMapper.Champions(state) : null,
            finished ? state.History.Select(r => MapGalleryRound(room, r, me)).ToList() : null);
    }

    private static GalleryRoundDto MapGalleryRound(Room room, PrompterRound round, Player me)
    {
        var tournament = round.Mode == PrompterMode.Tournament;
        return new GalleryRoundDto(
            round.Number,
            round.Mode.ToString(),
            round.ThemeTitle,
            tournament ? [] : round.Lineup.Select(e => MapIdea(room, e, me)).ToList(),
            tournament ? PrompterTournamentMapper.Map(room, round, me, revealed: true) : null);
    }

    private static bool IsDone(PrompterRound round, Guid playerId) => round.Stage switch
    {
        PrompterStage.Creating => round.EntryBy(playerId) is { Locked: true },
        PrompterStage.Presenting => round.CurrentPresentation?.PlayerId != playerId,
        PrompterStage.Fighting => PrompterGameService.InOverview(round)
            || PrompterBracket.Current(round) is not { } fight
            || !PrompterGameService.OwesFightVote(fight, playerId),
        _ => !PrompterGameService.OwesVote(round, playerId),
    };

    private static RoundDto MapRound(Room room, PrompterRound round, Player me)
    {
        var revealed = room.Phase is RoomPhase.Reveal or RoomPhase.Finished;
        var myEntry = round.EntryBy(me.Id);
        var lineup = round.Lineup.ToList();
        var current = round.CurrentPresentation;

        var status = revealed
            ? RoundStatus.Revealed
            : round.Stage switch
            {
                PrompterStage.Creating => CreatingStatus(myEntry),
                PrompterStage.Presenting => current?.PlayerId == me.Id ? RoundStatus.Presenting : RoundStatus.Watching,
                PrompterStage.Fighting => RoundStatus.Fighting,
                _ => round.VoteBy(me.Id) is not null
                    ? RoundStatus.Voted
                    : round.VotableFor(me.Id).Any() ? RoundStatus.NeedsVote : RoundStatus.NothingToVoteFor,
            };

        var tournament = round.Mode == PrompterMode.Tournament;
        var showLineup = !tournament && (revealed || round.Stage == PrompterStage.Voting);
        var outcome = revealed && !tournament ? PrompterScoring.Score(round) : null;
        var showBracket = tournament && (revealed || round.Stage == PrompterStage.Fighting);

        var awaitingAbsent = room.Phase == RoomPhase.Playing
            ? room.Players.Where(p => !p.IsConnected && !IsDone(round, p.Id)).Select(p => p.Name).ToList()
            : [];

        return new RoundDto(
            round.Number,
            round.Mode.ToString(),
            round.ThemeTitle,
            round.Questions,
            round.Stage.ToString(),
            status,
            YourEntry: round.Stage == PrompterStage.Creating && !revealed && myEntry is not null ? MapMyEntry(myEntry) : null,
            LockedIn: round.Entries.Count(e => e.Locked),
            Players: room.Players.Count,
            PresenterIntro: current is null
                ? null
                : new PresenterIntroDto(current.PlayerId, NameOf(room, round, current.PlayerId), current.PlayerId == me.Id, current.Shown),
            Presenter: current is { Shown: true } ? MapIdea(room, current, me) : null,
            PresenterNumber: current is null ? 0 : lineup.IndexOf(current) + 1,
            PresenterCount: lineup.Count,
            Ideas: showLineup ? lineup.Select(e => MapIdea(room, e, me)).ToList() : null,
            YourVote: round.VoteBy(me.Id)?.TargetId,
            VotesIn: round.Votes.Count,
            VotesExpected: round.Votes.Count + room.Players.Count(p => PrompterGameService.OwesVote(round, p.Id)),
            AwaitingAbsent: awaitingAbsent,
            Results: outcome is null ? null : MapResults(room, round, lineup, outcome, me),
            WinnerName: outcome?.Winner is { } winner ? NameOf(room, round, winner) : null,
            Tournament: showBracket ? PrompterTournamentMapper.Map(room, round, me, revealed) : null);
    }

    private static string CreatingStatus(PrompterEntry? entry) => entry switch
    {
        null => RoundStatus.NeedsAnswers,
        { Locked: true } => RoundStatus.LockedIn,
        { Status: EntryStatus.Generating } => RoundStatus.Generating,
        { Status: EntryStatus.Failed } => RoundStatus.Failed,
        _ => RoundStatus.Reviewing,
    };

    private static MyEntryDto MapMyEntry(PrompterEntry entry)
    {
        var ready = entry.Status == EntryStatus.Ready && entry.HasIdea;

        return new MyEntryDto(
            entry.Answers,
            entry.Status.ToString(),
            entry.PendingKind.ToString(),
            entry.Title,
            entry.Description,
            ImageUrl(entry),
            entry.Failure,
            entry.Rerolled,
            entry.Locked,
            CanReroll: ready && !entry.Rerolled && !entry.Locked,
            CanRetry: !entry.Locked && (entry.Status == EntryStatus.Failed || entry.ImageMissing),
            CanEditAnswers: entry.Status == EntryStatus.Failed && !entry.HasIdea,
            CanLockIn: ready && !entry.Locked);
    }

    private static IdeaDto MapIdea(Room room, PrompterEntry entry, Player me) =>
        new(
            entry.PlayerId,
            room.ById(entry.PlayerId)?.Name ?? entry.PlayerName ?? "Someone who left",
            IsYou: entry.PlayerId == me.Id,
            entry.Answers,
            entry.Title ?? "",
            entry.Description ?? "",
            ImageUrl(entry),
            entry.Rerolled);

    private static IReadOnlyList<ResultDto> MapResults(
        Room room,
        PrompterRound round,
        IReadOnlyList<PrompterEntry> lineup,
        PrompterOutcome outcome,
        Player me) =>
        lineup
            .Select(e => new ResultDto(
                e.PlayerId,
                NameOf(room, round, e.PlayerId),
                IsYou: e.PlayerId == me.Id,
                e.Title ?? "",
                ImageUrl(e),
                Votes: outcome.Votes.GetValueOrDefault(e.PlayerId),
                Points: outcome.Awards.GetValueOrDefault(e.PlayerId),
                IsWinner: outcome.Winner == e.PlayerId,
                VotedBy: round.Votes
                    .Where(v => v.TargetId == e.PlayerId)
                    .Select(v => NameOf(room, round, v.VoterId))
                    .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
                    .ToList()))
            .OrderByDescending(r => r.Points)
            .ThenBy(r => r.PlayerName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private static IReadOnlyList<LeaderboardEntryDto> Leaderboard(Room room, PrompterState state, Player me)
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
                tally?.VotesReceived ?? 0,
                tally?.RoundsWon ?? 0));
        }

        return result;
    }

    private static string? ImageUrl(PrompterEntry entry) =>
        entry.ImageId is { } id ? $"{ImageRoute}/{id}" : null;

    private static string NameOf(Room room, PrompterRound round, Guid playerId) =>
        room.ById(playerId)?.Name ?? round.NameOf(playerId) ?? "Someone who left";
}
