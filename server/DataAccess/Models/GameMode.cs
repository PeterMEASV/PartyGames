namespace DataAccess.Models;

public enum GameMode
{
    /// <summary>Everyone in one group. One clue giver, everyone else guesses, rotate by seat.</summary>
    FreeForAll,

    /// <summary>Pairs. Every team gets the same theme and secret; clues stay inside the team.</summary>
    Teams,
}
