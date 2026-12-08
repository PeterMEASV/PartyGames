namespace DataAccess.Models;

/// <summary>One group's clue for one round. Exists from the start of the round so it also names the giver.</summary>
public sealed class Clue
{
    public required long Id { get; init; }

    /// <summary>Null in free-for-all, where the whole room is the group.</summary>
    public required Guid? TeamId { get; init; }

    /// <summary>Null once the giver has left the room.</summary>
    public Guid? ClueGiverId { get; set; }

    public string? Text { get; set; }

    /// <summary>What the giver earned for this clue: the mean of their guessers' points.</summary>
    public int? Points { get; set; }

    /// <summary>The group sat this round out — giver was away and the host moved on.</summary>
    public bool Voided { get; set; }

    public bool Submitted => Text is not null;

    /// <summary>Nothing more will happen to this clue row this round.</summary>
    public bool Settled => Submitted || Voided || ClueGiverId is null;
}
