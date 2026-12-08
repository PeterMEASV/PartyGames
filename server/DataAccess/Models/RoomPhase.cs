namespace DataAccess.Models;

public enum RoomPhase
{
    /// <summary>Players arriving, host picking settings. Nothing has been rolled.</summary>
    Lobby,

    /// <summary>A round is live. Where each player is within it depends on their group.</summary>
    Playing,

    /// <summary>Every group is done with the round; the value and all guesses are on show.</summary>
    Reveal,

    /// <summary>The last round has been revealed and the leaderboard is up.</summary>
    Finished,
}
