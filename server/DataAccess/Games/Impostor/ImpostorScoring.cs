using DataAccess.Models;

namespace DataAccess.Games.Impostor;

/// <summary>What one round paid out, and why.</summary>
public sealed record RoundOutcome(
    bool Caught,
    IReadOnlyList<Guid> MostVoted,
    IReadOnlyDictionary<Guid, int> Awards,
    int FooledCount);

/// <summary>
/// The scoring, in one place. The service applies it and the reveal screen displays it, so the
/// numbers on screen can never drift from the numbers banked.
/// </summary>
public static class ImpostorScoring
{
    /// <summary>An innocent who pointed at the impostor — right even if the room outvoted them.</summary>
    public const int SpottedTheImpostor = 100;

    /// <summary>The impostor walked: the room either picked someone else or could not agree.</summary>
    public const int Survived = 100;

    /// <summary>Per innocent whose vote the impostor drew away from themselves.</summary>
    public const int PerFooledInnocent = 25;

    public static RoundOutcome Score(Room room, ImpostorRound round)
    {
        var awards = new Dictionary<Guid, int>();

        if (round.Voided || round.ImpostorId is not { } impostorId)
        {
            return new RoundOutcome(false, [], awards, 0);
        }

        var mostVoted = round.MostVoted();

        // A tie at the top means the room never settled on anyone, so the impostor walks.
        var caught = mostVoted.Count == 1 && mostVoted[0] == impostorId;

        var fooled = 0;
        foreach (var player in room.Players.Where(p => p.Id != impostorId))
        {
            var vote = round.VoteBy(player.Id);
            if (vote?.SuspectId == impostorId)
            {
                awards[player.Id] = SpottedTheImpostor;
            }
            else if (vote is { Skipped: false })
            {
                fooled++;
            }
        }

        var impostorAward = fooled * PerFooledInnocent + (caught ? 0 : Survived);
        if (impostorAward > 0)
        {
            awards[impostorId] = impostorAward;
        }

        return new RoundOutcome(caught, mostVoted, awards, fooled);
    }
}
