using DataAccess.Models;
using DataAccess.Rooms;
using Microsoft.AspNetCore.SignalR;

namespace API.Hubs;

/// <summary>
/// The hub methods every game shares — getting into a room, reclaiming a seat, leaving, and the
/// disconnect handling — plus the per-player broadcast. A game's hub derives from this, names its
/// rules, says how to map a room into that player's view, and adds its own methods.
/// </summary>
public abstract class RoomHubBase(RoomSessionService sessions) : Hub
{
    /// <summary>Client event carrying that player's personalised view of the room.</summary>
    protected const string StateEvent = "roomState";

    /// <summary>Client event for a rejected action. Caller only.</summary>
    protected const string ErrorEvent = "gameError";

    /// <summary>Client event carrying the caller's resume token. Caller only, never broadcast.</summary>
    protected const string SessionEvent = "session";

    /// <summary>Client event telling a player their room no longer exists for them.</summary>
    protected const string LeftEvent = "leftRoom";

    /// <summary>Client event telling a player to forget the token they tried to resume with.</summary>
    protected const string ExpiredEvent = "sessionExpired";

    /// <summary>Client event for a connection whose seat was just claimed somewhere else.</summary>
    protected const string TakenOverEvent = "takenOver";

    /// <summary>The game's rules — what to do on join and on leave.</summary>
    protected abstract IGameRules Rules { get; }

    /// <summary>
    /// One player's view of the room. This is where a game hides what that player must not see
    /// (a secret value, another team's clue), so it is the single place to get that right.
    /// </summary>
    protected abstract object MapState(Room room, string connectionId);

    // --- getting in and out -------------------------------------------

    public async Task CreateRoom(string playerName) =>
        await Apply(await sessions.CreateRoomAsync(Rules.GameId, Context.ConnectionId, playerName));

    public async Task JoinRoom(string code, string playerName) =>
        await Apply(await sessions.JoinRoomAsync(Rules, Context.ConnectionId, code, playerName));

    /// <summary>Called on connect when the browser still holds a token from an earlier session.</summary>
    public async Task Resume(string token) =>
        await Apply(await sessions.ResumeAsync(Rules.GameId, Context.ConnectionId, token));

    public async Task LeaveRoom()
    {
        var room = await sessions.LeaveRoomAsync(Rules, Context.ConnectionId);
        await Clients.Caller.SendAsync(LeftEvent);

        if (room is not null)
        {
            await BroadcastAsync(room);
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        // The seat is kept. The player is only marked away until their token brings them back.
        var room = await sessions.DisconnectAsync(Context.ConnectionId);
        if (room is not null)
        {
            await BroadcastAsync(room);
        }

        await base.OnDisconnectedAsync(exception);
    }

    // --- plumbing -----------------------------------------------------

    protected async Task Apply(GameResult result)
    {
        if (!result.Ok)
        {
            await Clients.Caller.SendAsync(result.SessionExpired ? ExpiredEvent : ErrorEvent, result.Error);
            return;
        }

        if (result.DisplacedConnectionId is { } displaced)
        {
            await Clients.Client(displaced).SendAsync(TakenOverEvent);
        }

        if (result.KickedConnectionId is { } kicked)
        {
            // Their row and token are gone, so from their side this is exactly like leaving.
            await Clients.Client(kicked).SendAsync(LeftEvent);
        }

        if (result.Session is { } session)
        {
            await Clients.Caller.SendAsync(SessionEvent, new SessionDto(session.Token, session.RoomCode));
        }

        await BroadcastAsync(result.Room!);
    }

    /// <summary>Sends every connected player in the room their own view.</summary>
    protected Task BroadcastAsync(Room room) => BroadcastAsync(Clients, room, MapState);

    /// <summary>
    /// The same broadcast, for code outside a hub call — work that finishes in the background
    /// reaches the room through an <c>IHubContext</c> and this.
    /// </summary>
    public static async Task BroadcastAsync(IHubClients<IClientProxy> clients, Room room, Func<Room, string, object> mapState)
    {
        foreach (var player in room.Players)
        {
            if (player.ConnectionId is not { } connectionId)
            {
                continue;
            }

            await clients.Client(connectionId).SendAsync(StateEvent, mapState(room, connectionId));
        }
    }
}

/// <summary>
/// Sent to one player over their own connection. The token is how their browser reclaims this
/// seat after a reload or a dropped socket, so it goes to nobody else.
/// </summary>
public sealed record SessionDto(string Token, string RoomCode);
