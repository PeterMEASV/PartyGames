using API.Hubs;
using DataAccess.Games.Procent;
using DataAccess.Models;
using DataAccess.Rooms;

namespace API.Games.Procent;

/// <summary>Quick Procent's hub: the shared room methods from the base, plus its own rules.</summary>
public sealed class ProcentHub(RoomSessionService sessions, ProcentGameService game) : RoomHubBase(sessions)
{
    protected override IGameRules Rules => game;

    protected override object MapState(Room room, string connectionId) => RoomStateMapper.For(room, connectionId);

    // --- lobby (host) -------------------------------------------------

    public async Task SetMode(string mode) =>
        await Apply(await game.SetModeAsync(Context.ConnectionId, mode));

    public async Task SetRounds(int rounds) =>
        await Apply(await game.SetRoundsAsync(Context.ConnectionId, rounds));

    public async Task SetPack(string pack, bool enabled) =>
        await Apply(await game.SetPackAsync(Context.ConnectionId, pack, enabled));

    public async Task ShuffleTeams() =>
        await Apply(await game.ShuffleTeamsAsync(Context.ConnectionId));

    public async Task ChooseTeam(int ordinal) =>
        await Apply(await game.ChooseTeamAsync(Context.ConnectionId, ordinal));

    public async Task KickPlayer(Guid playerId) =>
        await Apply(await game.KickPlayerAsync(Context.ConnectionId, playerId));

    public async Task StartGame() =>
        await Apply(await game.StartGameAsync(Context.ConnectionId));

    // --- playing ------------------------------------------------------

    public async Task SubmitClue(string clue) =>
        await Apply(await game.SubmitClueAsync(Context.ConnectionId, clue));

    public async Task SubmitGuess(int guess) =>
        await Apply(await game.SubmitGuessAsync(Context.ConnectionId, guess));

    public async Task SkipAbsent() =>
        await Apply(await game.SkipAbsentAsync(Context.ConnectionId));

    public async Task NextRound() =>
        await Apply(await game.NextRoundAsync(Context.ConnectionId));

    public async Task PlayAgain() =>
        await Apply(await game.PlayAgainAsync(Context.ConnectionId));
}
