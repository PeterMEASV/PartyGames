using DataAccess;
using DataAccess.Models;

namespace API.Games.Procent;

public sealed record ThemeDto(string Question, string LowLabel, string HighLabel, string Pack, string PackName);

/// <summary>A theme pack and whether this room has it switched on.</summary>
public sealed record PackDto(string Id, string Name, string Description, int Count, bool Enabled);

public sealed record PlayerDto(
    Guid Id,
    string Name,
    bool IsYou,
    bool IsHost,
    bool IsConnected,
    int Score,
    Guid? TeamId,
    // In the current round: giving the clue, guessing, or sitting out. Null outside a round.
    string? Role,
    // Whether they have done what the round is waiting on them for. Null outside a round.
    bool? Done,
    // Catch-up multiplier applies to them: this round while one is live, otherwise the next.
    bool Boosted);

public sealed record TeamDto(Guid Id, int Ordinal, string Name, int Score, IReadOnlyList<Guid> MemberIds, bool Boosted);

/// <summary>One group's outcome for the round: the clue, who gave it, and every guess at it.</summary>
public sealed record GroupResultDto(
    Guid? TeamId,
    string? TeamName,
    string ClueGiverName,
    string? Clue,
    bool Voided,
    int ClueGiverPoints,
    bool ClueGiverBoosted,
    IReadOnlyList<GuessResultDto> Guesses);

public sealed record GuessResultDto(
    Guid PlayerId,
    string PlayerName,
    bool IsYou,
    // Null when the host skipped an absent player.
    int? Guess,
    int? Distance,
    int Points,
    bool Boosted,
    string? Verdict);

public sealed record RoundDto(
    int Number,
    ThemeDto Theme,
    // Null until you are allowed to see it: clue givers always, everyone once revealed.
    int? SecretValue,
    // 'ClueGiver' | 'Guesser' | 'Spectator'
    string YourRole,
    // What the screen should show this player right now — see RoundStatus.
    string YourStatus,
    // Your group's clue, once it is in. During the round nobody else's clue is visible.
    string? Clue,
    string? ClueGiverName,
    // How many guesses the room is still waiting on, for the waiting screens.
    int GuessesIn,
    int GuessesExpected,
    // Who the round is waiting on and is currently away, so the host knows whether to skip.
    IReadOnlyList<string> AwaitingAbsent,
    // Only at reveal (and after): everyone's clues and guesses.
    IReadOnlyList<GroupResultDto>? Results);

public sealed record BestGuessDto(
    int RoundNumber,
    string ThemeQuestion,
    string Clue,
    int Guess,
    int Actual,
    int Points);

public sealed record LeaderboardEntryDto(
    int Rank,
    string Name,
    // The pair, in Teams mode. Null in free-for-all.
    IReadOnlyList<string>? Members,
    int Score,
    bool IsYou,
    BestGuessDto? BestGuess);

public sealed record RoomStateDto(
    string Code,
    // The game id, so the client can confirm it is rendering the right game for this room.
    string Game,
    string Phase,
    string Mode,
    int TotalRounds,
    IReadOnlyList<PackDto> Packs,
    int CurrentRound,
    bool YouAreHost,
    Guid YourId,
    int MaxPlayers,
    int MinRounds,
    int MaxRounds,
    int MaxRoundPoints,
    int CatchUpGap,
    double CatchUpMultiplier,
    IReadOnlyList<PlayerDto> Players,
    IReadOnlyList<TeamDto> Teams,
    RoundDto? Round,
    // Only once the game is finished.
    IReadOnlyList<LeaderboardEntryDto>? Leaderboard);

/// <summary>The strings in <see cref="RoundDto.YourStatus"/>. Mirrored in the client's types.</summary>
public static class RoundStatus
{
    public const string NeedsClue = "NeedsClue";
    public const string WaitingForGuesses = "WaitingForGuesses";
    public const string WaitingForClue = "WaitingForClue";
    public const string NeedsGuess = "NeedsGuess";
    public const string WaitingForOthers = "WaitingForOthers";
    public const string SittingOut = "SittingOut";
    public const string Revealed = "Revealed";
}

public static class RoomStateMapper
{
    /// <summary>
    /// Builds the view of the room for one specific player. The secret value and other groups'
    /// clues are filtered out here and nowhere else, so there is a single place to get this wrong.
    /// </summary>
    public static RoomStateDto For(Room room, string connectionId)
    {
        var me = room.ByConnection(connectionId)
                 ?? throw new InvalidOperationException("Mapping a room for a connection that is not in it.");

        var round = room.Round;
        var revealed = room.Phase is RoomPhase.Reveal or RoomPhase.Finished;

        // While a round exists its boost set is the truth (it was fixed at the start); otherwise
        // show who the next round would boost, so the lobby and leaderboard can say so.
        var boostedIds = round is not null ? round.BoostedIds : room.CatchUpIds().ToHashSet();
        bool PlayerBoosted(Player p) =>
            room.Mode == GameMode.FreeForAll
                ? boostedIds.Contains(p.Id)
                : p.TeamId is { } t && boostedIds.Contains(t);

        var players = room.Players
            .Select(p =>
            {
                string? role = null;
                bool? done = null;
                if (round is not null)
                {
                    (role, done) = RoleAndDone(room, round, p);
                }

                return new PlayerDto(
                    p.Id,
                    p.Name,
                    IsYou: p.Id == me.Id,
                    IsHost: room.IsHost(p),
                    IsConnected: p.IsConnected,
                    p.Score,
                    p.TeamId,
                    role,
                    done,
                    Boosted: PlayerBoosted(p));
            })
            .ToList();

        var teams = room.Teams
            .Select(t => new TeamDto(
                t.Id,
                t.Ordinal,
                t.Name,
                t.Score,
                room.GroupOf(t.Id).Select(p => p.Id).ToList(),
                Boosted: boostedIds.Contains(t.Id)))
            .ToList();

        var packs = ThemePacks.All
            .Select(p => new PackDto(p.Id, p.Name, p.Description, Themes.CountIn(p.Id), room.EnabledPacks.Contains(p.Id)))
            .ToList();

        return new RoomStateDto(
            room.Code,
            room.Game,
            room.Phase.ToString(),
            room.Mode.ToString(),
            room.TotalRounds,
            packs,
            room.CurrentRound,
            YouAreHost: room.IsHost(me),
            YourId: me.Id,
            Room.MaxPlayers,
            Room.MinRounds,
            Room.MaxRounds,
            Scoring.MaxPoints,
            Scoring.CatchUpGap,
            Scoring.CatchUpMultiplier,
            players,
            teams,
            round is null ? null : MapRound(room, round, me, revealed, PlayerBoosted),
            room.Phase == RoomPhase.Finished ? Leaderboard(room, me) : null);
    }

    private static (string Role, bool Done) RoleAndDone(Room room, Round round, Player player)
    {
        var groupClue = round.ClueFor(room.Mode == GameMode.Teams ? player.TeamId : null);

        if (groupClue is null || groupClue.Voided)
        {
            return ("Spectator", true);
        }

        if (groupClue.ClueGiverId == player.Id)
        {
            return ("ClueGiver", groupClue.Submitted);
        }

        return ("Guesser", round.GuessBy(player.Id) is not null);
    }

    private static RoundDto MapRound(Room room, Round round, Player me, bool revealed, Func<Player, bool> boosted)
    {
        var groupClue = round.ClueFor(room.Mode == GameMode.Teams ? me.TeamId : null);
        var (role, _) = RoleAndDone(room, round, me);
        var iGiveClues = round.IsClueGiver(me.Id);

        string status;
        if (revealed)
        {
            status = RoundStatus.Revealed;
        }
        else if (role == "Spectator" || groupClue is null)
        {
            status = RoundStatus.SittingOut;
        }
        else if (role == "ClueGiver")
        {
            status = groupClue.Submitted ? RoundStatus.WaitingForGuesses : RoundStatus.NeedsClue;
        }
        else if (!groupClue.Submitted)
        {
            status = RoundStatus.WaitingForClue;
        }
        else
        {
            status = round.GuessBy(me.Id) is null ? RoundStatus.NeedsGuess : RoundStatus.WaitingForOthers;
        }

        var liveClues = round.Clues.Where(c => c.Submitted).ToList();
        var expected = liveClues.Sum(c => room.GuessersFor(c).Count());
        var guessesIn = liveClues.Sum(c => room.GuessersFor(c).Count(p => round.GuessBy(p.Id) is not null));

        var awaitingAbsent = round.Clues
            .SelectMany(c =>
                !c.Settled
                    ? new[] { room.ById(c.ClueGiverId) }.OfType<Player>()
                    : c.Submitted
                        ? room.GuessersFor(c).Where(p => round.GuessBy(p.Id) is null)
                        : Enumerable.Empty<Player>())
            .Where(p => !p.IsConnected)
            .Select(p => p.Name)
            .Distinct()
            .ToList();

        var packName = ThemePacks.All.FirstOrDefault(p => p.Id == round.Theme.Pack)?.Name ?? round.Theme.Pack;

        return new RoundDto(
            round.Number,
            new ThemeDto(round.Theme.Question, round.Theme.LowLabel, round.Theme.HighLabel, round.Theme.Pack, packName),
            SecretValue: iGiveClues || revealed ? round.Value : null,
            YourRole: role,
            YourStatus: status,
            Clue: groupClue?.Text,
            ClueGiverName: room.ById(groupClue?.ClueGiverId)?.Name,
            GuessesIn: guessesIn,
            GuessesExpected: expected,
            AwaitingAbsent: awaitingAbsent,
            Results: revealed ? Results(room, round, me, boosted) : null);
    }

    private static IReadOnlyList<GroupResultDto> Results(Room room, Round round, Player me, Func<Player, bool> boosted) =>
        round.Clues
            .Select(clue =>
            {
                var team = room.TeamById(clue.TeamId);
                var giver = room.ById(clue.ClueGiverId);
                var guesses = room.GuessersFor(clue)
                    .Select(p => (Player: p, Guess: round.GuessBy(p.Id)))
                    .Where(x => x.Guess is not null)
                    .Select(x =>
                    {
                        var distance = x.Guess!.Value is { } v ? Math.Abs(v - round.Value) : (int?)null;
                        return new GuessResultDto(
                            x.Player.Id,
                            x.Player.Name,
                            IsYou: x.Player.Id == me.Id,
                            x.Guess.Value,
                            distance,
                            x.Guess.Points,
                            Boosted: boosted(x.Player),
                            distance is { } d ? Scoring.Verdict(d) : null);
                    })
                    .OrderByDescending(g => g.Points)
                    .ToList();

                return new GroupResultDto(
                    clue.TeamId,
                    team?.Name,
                    giver?.Name ?? "Someone who left",
                    clue.Text,
                    clue.Voided || clue.Text is null,
                    clue.Points ?? 0,
                    ClueGiverBoosted: giver is not null && boosted(giver),
                    guesses);
            })
            .ToList();

    private static IReadOnlyList<LeaderboardEntryDto> Leaderboard(Room room, Player me)
    {
        var bestByPlayer = room.BestGuesses.ToDictionary(b => b.PlayerId);

        if (room.Mode == GameMode.FreeForAll)
        {
            return Rank(room.Players
                .OrderByDescending(p => p.Score)
                .ThenBy(p => p.Seat)
                .Select(p => (
                    Name: p.Name,
                    Members: (IReadOnlyList<string>?)null,
                    p.Score,
                    IsYou: p.Id == me.Id,
                    Best: bestByPlayer.GetValueOrDefault(p.Id))));
        }

        return Rank(room.Teams
            .OrderByDescending(t => t.Score)
            .ThenBy(t => t.Ordinal)
            .Select(t =>
            {
                var members = room.GroupOf(t.Id).OrderBy(p => p.Seat).ToList();
                var best = members
                    .Select(p => bestByPlayer.GetValueOrDefault(p.Id))
                    .Where(b => b is not null)
                    .MaxBy(b => b!.Points);

                return (
                    Name: t.Name,
                    Members: (IReadOnlyList<string>?)members.Select(p => p.Name).ToList(),
                    t.Score,
                    IsYou: members.Any(p => p.Id == me.Id),
                    Best: best);
            }));
    }

    /// <summary>Dense ranking: equal scores share a rank.</summary>
    private static IReadOnlyList<LeaderboardEntryDto> Rank(
        IEnumerable<(string Name, IReadOnlyList<string>? Members, int Score, bool IsYou, BestGuess? Best)> rows)
    {
        var result = new List<LeaderboardEntryDto>();
        var rank = 0;
        int? previousScore = null;

        foreach (var row in rows)
        {
            if (row.Score != previousScore)
            {
                rank = result.Count + 1;
                previousScore = row.Score;
            }

            result.Add(new LeaderboardEntryDto(
                rank,
                row.Name,
                row.Members,
                row.Score,
                row.IsYou,
                row.Best is null
                    ? null
                    : new BestGuessDto(
                        row.Best.RoundNumber,
                        row.Best.ThemeQuestion,
                        row.Best.Clue,
                        row.Best.Guess,
                        row.Best.Actual,
                        row.Best.Points)));
        }

        return result;
    }
}
