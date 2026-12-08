using DataAccess.Models;
using Npgsql;

namespace DataAccess.Rooms;

/// <summary>
/// What a game has to tell the shared room layer. Rooms, seats, tokens, the host and the lobby
/// door are handled once for every game; these are the two moments a game needs a say.
/// </summary>
public interface IGameRules
{
    /// <summary>The id from <see cref="GameCatalog"/> this rule set belongs to.</summary>
    string GameId { get; }

    /// <summary>
    /// Hydrate this game's own state onto a freshly loaded room — its round, its settings,
    /// whatever it keeps in its own tables. The shared layer loads only the room and its players,
    /// so a room for one game never pays to load another's state.
    /// </summary>
    Task LoadStateAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room);

    /// <summary>A player has just been seated in the lobby (the row is not inserted yet).</summary>
    Task OnJoinedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room, Player player);

    /// <summary>
    /// A player has been removed (left or kicked). The room still has at least one player and the
    /// host has already been reassigned if needed. Repair whatever the game was waiting on them for.
    /// </summary>
    Task OnPlayerRemovedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room, Player leaving);
}
