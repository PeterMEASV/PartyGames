using DataAccess.Models;
using Npgsql;

namespace DataAccess.Rooms;

/// <summary>The outcome of a hub action: the room to broadcast, or why it was refused.</summary>
public readonly record struct GameResult(
    Room? Room,
    string? Error = null,
    PlayerSession? Session = null,
    bool SessionExpired = false,
    string? DisplacedConnectionId = null,
    string? KickedConnectionId = null)
{
    public bool Ok => Error is null;

    public static GameResult Success(Room room) => new(room);

    public static GameResult Fail(string error) => new(null, error);

    /// <summary>The token is no longer good for anything — the client should forget it.</summary>
    public static GameResult Expired(string error) => new(null, error, SessionExpired: true);

    public static GameResult WithSession(Room room, Player player) =>
        Success(room) with { Session = new PlayerSession(player.Id, player.Token, room.Code) };
}

/// <summary>A rule that runs inside a locked room transaction on behalf of one player.</summary>
public delegate Task<GameResult> RoomAction(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room, Player me);

/// <summary>A rule that runs inside a locked room transaction on nobody's behalf — see <see cref="RoomSessionService.OnRoomAsync"/>.</summary>
public delegate Task<GameResult> SystemRoomAction(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room);

/// <summary>What the landing page needs to route a code: which game, and whether it can still be joined.</summary>
public sealed record RoomSummary(string Code, string Game, string Phase, int Players, int MaxPlayers);

public static class Text
{
    public static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}

/// <summary>
/// Everything about rooms that is the same for every game: creating and joining, resume tokens,
/// the host, leaving and disconnecting, and the locked-transaction plumbing every game rule runs
/// inside. A game plugs in through <see cref="IGameRules"/> and builds its own rules on top of
/// <see cref="InRoomAsync"/> / <see cref="AsHost"/>.
/// </summary>
public sealed class RoomSessionService(Database database, GameRepository repository, GameRules gameRules)
{
    private const int MaxNameLength = 20;
    private const int CodeAttempts = 8;

    /// <summary>
    /// Loads a room and asks its game to hydrate its own state on top. Every read of a room goes
    /// through here, so no caller can forget the second half.
    /// </summary>
    private async Task<Room?> LoadAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string code)
    {
        var room = await repository.LoadRoomAsync(connection, transaction, code);
        if (room is not null)
        {
            await gameRules.For(room.Game).LoadStateAsync(connection, transaction, room);
        }

        return room;
    }

    // --- getting in ---------------------------------------------------

    public async Task<GameResult> CreateRoomAsync(string game, string connectionId, string playerName)
    {
        if (!GameCatalog.IsAvailable(game))
        {
            return GameResult.Fail("That game is not available.");
        }

        var name = CleanName(playerName);
        if (name is null)
        {
            return GameResult.Fail("Pick a name first.");
        }

        await using var connection = await database.OpenAsync();

        for (var attempt = 0; attempt < CodeAttempts; attempt++)
        {
            await using var transaction = await connection.BeginTransactionAsync();
            var code = RoomCodes.New();

            try
            {
                await repository.InsertRoomAsync(connection, transaction, code, game);
            }
            catch (PostgresException e) when (e.SqlState == GameRepository.UniqueViolation)
            {
                // Someone already holds that code. Roll back and draw another.
                await transaction.RollbackAsync();
                continue;
            }

            var player = NewPlayer(name, seat: 0, connectionId);
            await repository.InsertPlayerAsync(connection, transaction, code, player);

            var room = new Room { Code = code, Game = game, HostId = player.Id, Players = { player } };
            await repository.SaveRoomAsync(connection, transaction, room);

            // A brand new room still needs its game's state on it — defaults and all — because
            // the very next thing that happens is mapping it for the player who just created it.
            await gameRules.For(game).LoadStateAsync(connection, transaction, room);

            await transaction.CommitAsync();

            return GameResult.WithSession(room, player);
        }

        return GameResult.Fail("Could not allocate a room code. Try again.");
    }

    public async Task<GameResult> JoinRoomAsync(IGameRules rules, string connectionId, string code, string playerName)
    {
        var name = CleanName(playerName);
        if (name is null)
        {
            return GameResult.Fail("Pick a name first.");
        }

        var wanted = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (wanted.Length == 0)
        {
            return GameResult.Fail("Enter a room code.");
        }

        await using var connection = await database.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        if (!await repository.LockRoomAsync(connection, transaction, wanted))
        {
            return GameResult.Fail("No room with that code.");
        }

        var room = (await LoadAsync(connection, transaction, wanted))!;

        if (room.Game != rules.GameId)
        {
            var other = GameCatalog.Find(room.Game)?.Name ?? "another game";
            return GameResult.Fail($"That code is for {other}.");
        }

        if (room.ByConnection(connectionId) is { } already)
        {
            return GameResult.WithSession(room, already);
        }

        if (room.Phase != RoomPhase.Lobby)
        {
            return GameResult.Fail("That game has already started.");
        }

        if (room.IsFull)
        {
            return GameResult.Fail($"That room is full ({Room.MaxPlayers} players).");
        }

        var player = NewPlayer(UniqueName(room, name), room.NextFreeSeat(), connectionId);
        room.Players.Add(player);

        await rules.OnJoinedAsync(connection, transaction, room, player);

        await repository.InsertPlayerAsync(connection, transaction, room.Code, player);
        await repository.SaveRoomAsync(connection, transaction, room);
        await transaction.CommitAsync();

        return GameResult.WithSession(room, player);
    }

    /// <summary>Reclaims a seat on a new connection using the token the browser kept.</summary>
    public async Task<GameResult> ResumeAsync(string game, string connectionId, string token)
    {
        var cleaned = (token ?? string.Empty).Trim();
        if (cleaned.Length == 0)
        {
            return GameResult.Expired("No session to resume.");
        }

        await using var connection = await database.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var code = await repository.FindRoomCodeByTokenAsync(connection, transaction, cleaned);
        if (code is null || !await repository.LockRoomAsync(connection, transaction, code))
        {
            return GameResult.Expired("That game is over.");
        }

        var room = await LoadAsync(connection, transaction, code);
        var player = room?.Players.FirstOrDefault(p => p.Token == cleaned);
        if (room is null || player is null)
        {
            return GameResult.Expired("That game is over.");
        }

        if (room.Game != game)
        {
            // A token from one game presented to another's hub. Not expired — just the wrong door.
            return GameResult.Fail($"That seat belongs to {GameCatalog.Find(room.Game)?.Name ?? "another game"}.");
        }

        // If the seat was still live somewhere else (a duplicated tab, say), that connection is
        // about to lose it — hand it back so the hub can tell them rather than leaving them stale.
        var displaced = player.ConnectionId is { } previous && previous != connectionId ? previous : null;

        await repository.AttachConnectionAsync(connection, transaction, player.Id, connectionId);
        await transaction.CommitAsync();

        player.ConnectionId = connectionId;
        return GameResult.WithSession(room, player) with { DisplacedConnectionId = displaced };
    }

    // --- getting out --------------------------------------------------

    /// <summary>
    /// Gives up the seat for good: the player row and their token are deleted, so that browser
    /// cannot resume. Returns the room for whoever is left, or null once it is empty.
    /// </summary>
    public async Task<Room?> LeaveRoomAsync(IGameRules rules, string connectionId)
    {
        await using var connection = await database.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var code = await repository.FindRoomCodeByConnectionAsync(connection, transaction, connectionId);
        if (code is null || !await repository.LockRoomAsync(connection, transaction, code))
        {
            return null;
        }

        var room = (await LoadAsync(connection, transaction, code))!;
        var me = room.ByConnection(connectionId);
        if (me is null)
        {
            return null;
        }

        var stillThere = await RemovePlayerAsync(rules, connection, transaction, room, me);
        await transaction.CommitAsync();
        return stillThere ? room : null;
    }

    /// <summary>
    /// A socket dropped. The seat and the round are kept exactly as they were — the player is
    /// simply marked away until their token brings them back.
    /// </summary>
    public async Task<Room?> DisconnectAsync(string connectionId)
    {
        await using var connection = await database.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var code = await repository.FindRoomCodeByConnectionAsync(connection, transaction, connectionId);
        if (code is null || !await repository.LockRoomAsync(connection, transaction, code))
        {
            return null;
        }

        await repository.DetachConnectionAsync(connection, transaction, connectionId);
        var room = await LoadAsync(connection, transaction, code);
        await transaction.CommitAsync();
        return room;
    }

    /// <summary>
    /// Takes a player out of the room and repairs what every game shares: an empty room is deleted,
    /// a departed host is replaced by the lowest seat. The game repairs the rest through its rules.
    /// Returns false if the room itself was deleted.
    /// </summary>
    public async Task<bool> RemovePlayerAsync(
        IGameRules rules,
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Room room,
        Player leaving)
    {
        await repository.DeletePlayerAsync(connection, transaction, leaving.Id);
        room.Players.Remove(leaving);

        if (room.Players.Count == 0)
        {
            await repository.DeleteRoomAsync(connection, transaction, room.Code);
            return false;
        }

        if (room.HostId == leaving.Id)
        {
            room.HostId = room.Players.MinBy(p => p.Seat)!.Id;
        }

        await rules.OnPlayerRemovedAsync(connection, transaction, room, leaving);
        await repository.SaveRoomAsync(connection, transaction, room);
        return true;
    }

    // --- looking up ---------------------------------------------------

    /// <summary>For the landing page: which game a code belongs to, without joining anything.</summary>
    public async Task<RoomSummary?> LookupAsync(string code)
    {
        var wanted = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (wanted.Length == 0)
        {
            return null;
        }

        await using var connection = await database.OpenAsync();
        return await repository.LookupRoomAsync(connection, wanted);
    }

    // --- plumbing for game rules --------------------------------------

    /// <summary>Find the caller's room, lock it, run the rule, commit if it passed.</summary>
    public async Task<GameResult> InRoomAsync(string connectionId, RoomAction action)
    {
        await using var connection = await database.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var code = await repository.FindRoomCodeByConnectionAsync(connection, transaction, connectionId);
        if (code is null || !await repository.LockRoomAsync(connection, transaction, code))
        {
            return GameResult.Fail("You are not in a room.");
        }

        var room = (await LoadAsync(connection, transaction, code))!;
        var me = room.ByConnection(connectionId);
        if (me is null)
        {
            return GameResult.Fail("You are not in a room.");
        }

        var result = await action(connection, transaction, room, me);
        if (result.Ok)
        {
            await transaction.CommitAsync();
        }

        return result;
    }

    /// <summary>
    /// Lock a room by its code and run a rule on no player's behalf — for work that finishes
    /// outside a hub call, such as a slow AI generation landing its result. Commits if it passed.
    /// Fails quietly if the room has gone in the meantime.
    /// </summary>
    public async Task<GameResult> OnRoomAsync(string code, SystemRoomAction action)
    {
        await using var connection = await database.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        if (!await repository.LockRoomAsync(connection, transaction, code))
        {
            return GameResult.Fail("That room is gone.");
        }

        var room = (await LoadAsync(connection, transaction, code))!;
        var result = await action(connection, transaction, room);
        if (result.Ok)
        {
            await transaction.CommitAsync();
        }

        return result;
    }

    public Task<GameResult> AsHost(string connectionId, RoomAction action) =>
        InRoomAsync(connectionId, (connection, transaction, room, me) =>
            room.IsHost(me)
                ? action(connection, transaction, room, me)
                : Task.FromResult(GameResult.Fail("Only the host can do that.")));

    public Task<GameResult> AsHostInLobby(string connectionId, RoomAction action) =>
        AsHost(connectionId, (connection, transaction, room, me) =>
            room.Phase == RoomPhase.Lobby
                ? action(connection, transaction, room, me)
                : Task.FromResult(GameResult.Fail("Settings are locked once the game starts.")));

    // --- helpers ------------------------------------------------------

    private static Player NewPlayer(string name, int seat, string connectionId) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Token = PlayerTokens.New(),
        Seat = seat,
        ConnectionId = connectionId,
    };

    /// <summary>With a roomful of people, two Sams would be confusing on the leaderboard.</summary>
    private static string UniqueName(Room room, string name)
    {
        var taken = room.Players.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(name))
        {
            return name;
        }

        for (var n = 2; ; n++)
        {
            var candidate = Text.Truncate(name, MaxNameLength - 4) + $" ({n})";
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private static string? CleanName(string? name)
    {
        var cleaned = (name ?? string.Empty).Trim();
        return cleaned.Length == 0 ? null : Text.Truncate(cleaned, MaxNameLength);
    }
}
