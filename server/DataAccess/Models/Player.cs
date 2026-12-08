namespace DataAccess.Models;

public sealed class Player
{
    public required Guid Id { get; init; }

    public required string Name { get; set; }

    /// <summary>
    /// The player's real identity. A browser keeps this and presents it to reclaim the seat
    /// after a reconnect, so it must never be handed to anyone else.
    /// </summary>
    public required string Token { get; init; }

    /// <summary>Join order. Drives clue-giver rotation in free-for-all and host succession.</summary>
    public required int Seat { get; init; }

    /// <summary>Where this player is connected right now, or null while they are away.</summary>
    public string? ConnectionId { get; set; }

    public int Score { get; set; }

    /// <summary>Null in free-for-all, or while unassigned in the lobby.</summary>
    public Guid? TeamId { get; set; }

    public bool IsConnected => ConnectionId is not null;
}
