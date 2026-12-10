using API.Hubs;
using DataAccess.Games.Prompter;
using DataAccess.Models;
using DataAccess.Rooms;

namespace API.Games.Prompter;

/// <summary>Prompter's hub: the shared room methods from the base, plus its own rules.</summary>
public sealed class PrompterHub(RoomSessionService sessions, PrompterGameService game) : RoomHubBase(sessions)
{
    protected override IGameRules Rules => game;

    protected override object MapState(Room room, string connectionId) =>
        PrompterStateMapper.For(room, connectionId);

    // --- lobby (host) -------------------------------------------------

    public async Task SetRounds(int rounds) =>
        await Apply(await game.SetRoundsAsync(Context.ConnectionId, rounds));

    public async Task SetMode(string mode) =>
        await Apply(await game.SetModeAsync(Context.ConnectionId, mode));

    public async Task KickPlayer(Guid playerId) =>
        await Apply(await game.KickPlayerAsync(Context.ConnectionId, playerId));

    public async Task StartGame() =>
        await Apply(await game.StartGameAsync(Context.ConnectionId));

    // --- creating -----------------------------------------------------

    public async Task SubmitAnswers(string answer1, string answer2, string answer3) =>
        await Apply(await game.SubmitAnswersAsync(Context.ConnectionId, answer1, answer2, answer3));

    public async Task Reroll() =>
        await Apply(await game.RerollAsync(Context.ConnectionId));

    public async Task Retry() =>
        await Apply(await game.RetryAsync(Context.ConnectionId));

    public async Task LockIn() =>
        await Apply(await game.LockInAsync(Context.ConnectionId));

    // --- presenting and voting ----------------------------------------

    public async Task NextPresentation() =>
        await Apply(await game.NextPresentationAsync(Context.ConnectionId));

    public async Task ShowPresentation() =>
        await Apply(await game.ShowPresentationAsync(Context.ConnectionId));

    public async Task SubmitVote(Guid targetId) =>
        await Apply(await game.SubmitVoteAsync(Context.ConnectionId, targetId));

    // --- tournament ---------------------------------------------------

    public async Task SubmitFightVote(Guid pickId) =>
        await Apply(await game.SubmitFightVoteAsync(Context.ConnectionId, pickId));

    public async Task StartBracketRound() =>
        await Apply(await game.StartBracketRoundAsync(Context.ConnectionId));

    public async Task NextFight() =>
        await Apply(await game.NextFightAsync(Context.ConnectionId));

    public async Task RetryFight() =>
        await Apply(await game.RetryFightAsync(Context.ConnectionId));

    public async Task HostSkip() =>
        await Apply(await game.HostSkipAsync(Context.ConnectionId));

    public async Task NextRound() =>
        await Apply(await game.NextRoundAsync(Context.ConnectionId));

    public async Task PlayAgain() =>
        await Apply(await game.PlayAgainAsync(Context.ConnectionId));
}
