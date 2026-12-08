using DataAccess.Models;

namespace DataAccess.Games.Impostor;

/// <summary>Where a live round has got to. The room's own phase covers Lobby/Playing/Reveal/Finished.</summary>
public enum ImpostorStage
{
    /// <summary>Everyone is writing an answer. The impostor is guessing at the question.</summary>
    Answering,

    /// <summary>All answers are on the table and everyone is voting for the impostor.</summary>
    Voting,
}

public sealed class ImpostorAnswer
{
    public required long Id { get; init; }
    public required Guid PlayerId { get; init; }

    /// <summary>Null when the host skipped a player who was away.</summary>
    public required string? Text { get; init; }

    public bool Skipped => Text is null;
}

public sealed class ImpostorVote
{
    public required long Id { get; init; }
    public required Guid VoterId { get; init; }

    /// <summary>Null when the host skipped a player who was away.</summary>
    public required Guid? SuspectId { get; init; }

    public bool Skipped => SuspectId is null;
}

public sealed class ImpostorRound
{
    public required long Id { get; init; }
    public required int Number { get; init; }

    /// <summary>The question everyone but the impostor can see.</summary>
    public required string PromptText { get; init; }

    public required string PromptPack { get; init; }
    public required AnswerFormat Format { get; init; }
    public required int EmojiCount { get; init; }

    /// <summary>
    /// What the impostor is told — "a food", "a number of hours". Stored per round so it survives
    /// later edits to the prompt catalogue; empty for rounds played before subjects existed.
    /// </summary>
    public required string AnswerHint { get; init; }

    /// <summary>Who is in the dark. Null once that player has left, which voids the round.</summary>
    public Guid? ImpostorId { get; set; }

    public ImpostorStage Stage { get; set; } = ImpostorStage.Answering;

    /// <summary>Nobody can be scored on this round — the impostor left partway through.</summary>
    public bool Voided { get; set; }

    public List<ImpostorAnswer> Answers { get; init; } = new();
    public List<ImpostorVote> Votes { get; init; } = new();

    public ImpostorAnswer? AnswerBy(Guid playerId) => Answers.FirstOrDefault(a => a.PlayerId == playerId);

    public ImpostorVote? VoteBy(Guid playerId) => Votes.FirstOrDefault(v => v.VoterId == playerId);

    public bool IsImpostor(Guid playerId) => ImpostorId == playerId;

    /// <summary>How many votes each player drew. Skipped votes count for nobody.</summary>
    public Dictionary<Guid, int> VoteTally()
    {
        var tally = new Dictionary<Guid, int>();
        foreach (var vote in Votes)
        {
            if (vote.SuspectId is { } suspect)
            {
                tally[suspect] = tally.GetValueOrDefault(suspect) + 1;
            }
        }

        return tally;
    }

    /// <summary>
    /// Whoever drew the most votes. Empty on a tie at the top with nobody clearly ahead — a tie
    /// means the room did not settle on anyone, so the impostor walks.
    /// </summary>
    public IReadOnlyList<Guid> MostVoted()
    {
        var tally = VoteTally();
        if (tally.Count == 0)
        {
            return [];
        }

        var top = tally.Values.Max();
        return tally.Where(kv => kv.Value == top).Select(kv => kv.Key).ToList();
    }
}

/// <summary>
/// The impostor game's slice of a room. Hydrated onto the shared <see cref="Room"/> by the game's
/// own rules, so the shared room layer never has to know it exists.
/// </summary>
public sealed class ImpostorState
{
    public HashSet<string> EnabledPacks { get; init; } = new(ImpostorPacks.DefaultIds, StringComparer.Ordinal);

    public ImpostorRound? Round { get; set; }

    /// <summary>Per-player totals for the end-of-game leaderboard. Only loaded once finished.</summary>
    public List<ImpostorTally> Tallies { get; init; } = new();
}
