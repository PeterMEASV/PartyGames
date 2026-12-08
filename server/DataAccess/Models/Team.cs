namespace DataAccess.Models;

public sealed class Team
{
    public required Guid Id { get; init; }

    /// <summary>1-based, for "Team 2" in the UI.</summary>
    public required int Ordinal { get; init; }

    public int Score { get; set; }

    /// <summary>Who gave the clue last within this team, so the pair alternates.</summary>
    public Guid? LastClueGiverId { get; set; }

    public string Name => $"Team {Ordinal}";
}
