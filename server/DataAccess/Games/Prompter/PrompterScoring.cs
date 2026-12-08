namespace DataAccess.Games.Prompter;

/// <summary>What one round paid out, and to whom.</summary>
public sealed record PrompterOutcome(
    IReadOnlyDictionary<Guid, int> Votes,
    Guid? Winner,
    IReadOnlyDictionary<Guid, int> Awards);

/// <summary>
/// The scoring, in one place. The service banks it and the reveal screen shows it, so the two can
/// never disagree.
/// </summary>
public static class PrompterScoring
{
    public const int PerVote = 1;

    /// <summary>For drawing the most votes outright. A tie at the top pays nobody this.</summary>
    public const int WinnerBonus = 1;

    public static PrompterOutcome Score(PrompterRound round)
    {
        var tally = round.VoteTally();
        var awards = tally.ToDictionary(kv => kv.Key, kv => kv.Value * PerVote);

        Guid? winner = null;
        if (tally.Count > 0)
        {
            var top = tally.Values.Max();
            var leaders = tally.Where(kv => kv.Value == top).Select(kv => kv.Key).ToList();
            if (leaders.Count == 1)
            {
                winner = leaders[0];
                awards[winner.Value] = awards.GetValueOrDefault(winner.Value) + WinnerBonus;
            }
        }

        return new PrompterOutcome(tally, winner, awards);
    }
}
