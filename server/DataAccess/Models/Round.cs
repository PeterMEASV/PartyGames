namespace DataAccess.Models;

public sealed class Round
{
    public required long Id { get; init; }

    public required int Number { get; init; }

    public required Theme Theme { get; init; }

    /// <summary>
    /// The secret 0-100 value, the same for every group this round. Never leaves the server for
    /// a guessing player until <see cref="RoomPhase.Reveal"/>.
    /// </summary>
    public required int Value { get; init; }

    /// <summary>
    /// Who gets the catch-up multiplier this round — player ids in free-for-all, team ids in
    /// teams. Fixed when the round starts so it cannot shift as guesses come in.
    /// </summary>
    public HashSet<Guid> BoostedIds { get; init; } = new();

    /// <summary>One per group that is taking part this round.</summary>
    public List<Clue> Clues { get; init; } = new();

    public List<Guess> Guesses { get; init; } = new();

    public Clue? ClueFor(Guid? teamId) => Clues.FirstOrDefault(c => c.TeamId == teamId);

    public Guess? GuessBy(Guid playerId) => Guesses.FirstOrDefault(g => g.PlayerId == playerId);

    public bool IsClueGiver(Guid playerId) => Clues.Any(c => c.ClueGiverId == playerId);
}
