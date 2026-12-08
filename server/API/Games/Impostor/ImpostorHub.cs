using API.Hubs;
using DataAccess.Games.Impostor;
using DataAccess.Models;
using DataAccess.Rooms;

namespace API.Games.Impostor;

/// <summary>The Impostor's hub: the shared room methods from the base, plus its own rules.</summary>
public sealed class ImpostorHub(RoomSessionService sessions, ImpostorGameService game) : RoomHubBase(sessions)
{
    protected override IGameRules Rules => game;

    protected override object MapState(Room room, string connectionId) =>
        ImpostorStateMapper.For(room, connectionId);

    // --- lobby (host) -------------------------------------------------

    public async Task SetRounds(int rounds) =>
        await Apply(await game.SetRoundsAsync(Context.ConnectionId, rounds));

    public async Task SetPack(string pack, bool enabled) =>
        await Apply(await game.SetPackAsync(Context.ConnectionId, pack, enabled));

    public async Task KickPlayer(Guid playerId) =>
        await Apply(await game.KickPlayerAsync(Context.ConnectionId, playerId));

    public async Task StartGame() =>
        await Apply(await game.StartGameAsync(Context.ConnectionId));

    // --- playing ------------------------------------------------------

    public async Task SubmitAnswer(string answer) =>
        await Apply(await game.SubmitAnswerAsync(Context.ConnectionId, answer));

    public async Task SubmitVote(Guid suspectId) =>
        await Apply(await game.SubmitVoteAsync(Context.ConnectionId, suspectId));

    public async Task SkipAbsent() =>
        await Apply(await game.SkipAbsentAsync(Context.ConnectionId));

    public async Task NextRound() =>
        await Apply(await game.NextRoundAsync(Context.ConnectionId));

    public async Task PlayAgain() =>
        await Apply(await game.PlayAgainAsync(Context.ConnectionId));
}
