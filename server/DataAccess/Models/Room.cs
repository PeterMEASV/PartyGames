namespace DataAccess.Models;

public sealed class Room
{
    public const int MaxPlayers = 12;
    public const int MinRounds = 1;
    public const int MaxRounds = 30;
    public const int DefaultRounds = 6;
    public const int TeamSize = 2;

    public required string Code { get; init; }

    /// <summary>Which game this room is for — an id from <see cref="GameCatalog"/>. Fixed at creation.</summary>
    public string Game { get; init; } = GameCatalog.Procent;

    public RoomPhase Phase { get; set; } = RoomPhase.Lobby;

    public GameMode Mode { get; set; } = GameMode.FreeForAll;

    public int TotalRounds { get; set; } = DefaultRounds;

    /// <summary>Which theme packs are in this room's draw. Host-controlled; never empty.</summary>
    public HashSet<string> EnabledPacks { get; init; } = new(ThemePacks.DefaultIds, StringComparer.Ordinal);

    /// <summary>
    /// Who would get the catch-up multiplier if a round started now: player ids in free-for-all,
    /// team ids in teams. See <see cref="Scoring.IsBehind"/> for the rule.
    /// </summary>
    public IEnumerable<Guid> CatchUpIds() =>
        Mode == GameMode.FreeForAll
            ? Players
                .Where(p => Scoring.IsBehind(p.Score, Players.Where(o => o.Id != p.Id).Select(o => o.Score)))
                .Select(p => p.Id)
            : Teams
                .Where(t => Scoring.IsBehind(t.Score, Teams.Where(o => o.Id != t.Id).Select(o => o.Score)))
                .Select(t => t.Id);

    /// <summary>0 in the lobby, then 1-based.</summary>
    public int CurrentRound { get; set; }

    public Guid? HostId { get; set; }

    /// <summary>Free-for-all rotation: whoever sits after this player gives the next clue.</summary>
    public Guid? LastClueGiverId { get; set; }

    /// <summary>
    /// The current game's own state, hydrated by its rules in <c>IGameRules.LoadStateAsync</c> and
    /// cast back by that same game. The shared room layer never looks inside.
    /// New games keep their state here rather than widening this class; Quick Procent predates
    /// that and still uses the fields below.
    /// </summary>
    public object? GameState { get; set; }

    public List<Player> Players { get; init; } = new();

    public List<Team> Teams { get; init; } = new();

    public Round? Round { get; set; }

    /// <summary>Each player's single best guess, loaded only for the leaderboard.</summary>
    public List<BestGuess> BestGuesses { get; init; } = new();

    public bool IsFull => Players.Count >= MaxPlayers;

    public bool IsLastRound => CurrentRound >= TotalRounds;

    public bool InProgress => Phase is RoomPhase.Playing or RoomPhase.Reveal;

    public Player? ByConnection(string connectionId) =>
        Players.FirstOrDefault(p => p.ConnectionId == connectionId);

    public Player? ById(Guid? id) => id is null ? null : Players.FirstOrDefault(p => p.Id == id);

    public Team? TeamById(Guid? id) => id is null ? null : Teams.FirstOrDefault(t => t.Id == id);

    public bool IsHost(Player player) => player.Id == HostId;

    /// <summary>Everyone who shares a clue with this player: the whole room, or their team.</summary>
    public IEnumerable<Player> GroupOf(Guid? teamId) =>
        Mode == GameMode.FreeForAll
            ? Players
            : Players.Where(p => p.TeamId == teamId);

    public IEnumerable<Player> GuessersFor(Clue clue) =>
        GroupOf(clue.TeamId).Where(p => p.Id != clue.ClueGiverId);

    /// <summary>Lowest seat number not currently taken.</summary>
    public int NextFreeSeat()
    {
        var taken = Players.Select(p => p.Seat).ToHashSet();
        var seat = 0;
        while (taken.Contains(seat))
        {
            seat++;
        }

        return seat;
    }

    /// <summary>
    /// Nothing is still owed by anyone: every group has either submitted its clue or sat out,
    /// and every guesser in a live group has a guess row (real or skipped).
    /// </summary>
    public bool RoundIsComplete()
    {
        if (Round is null)
        {
            return false;
        }

        foreach (var clue in Round.Clues)
        {
            if (!clue.Settled)
            {
                return false;
            }

            if (!clue.Submitted)
            {
                continue;
            }

            if (GuessersFor(clue).Any(p => Round.GuessBy(p.Id) is null))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>A player's closest call across the whole game, for the leaderboard.</summary>
public sealed record BestGuess(
    Guid PlayerId,
    int RoundNumber,
    string ThemeQuestion,
    string Clue,
    int Guess,
    int Actual,
    int Points);
