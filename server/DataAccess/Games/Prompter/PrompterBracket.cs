namespace DataAccess.Games.Prompter;

/// <summary>
/// Where a bracket position stands: still being fought over (<see cref="Known"/> false), or
/// settled — on a player, or on nobody (a bye, or every candidate left).
/// </summary>
public readonly record struct BracketSlot(bool Known, Guid? Player)
{
    public static readonly BracketSlot Unknown = new(false, null);

    public static BracketSlot Of(Guid? player) => new(true, player);
}

/// <summary>
/// Single elimination, worked out from the seeds and the fights decided so far — nothing about
/// who meets whom is stored beyond that, so a player leaving can never leave the bracket in a
/// state that disagrees with itself.
///
/// Positions are numbered by round (1 = opening round, <see cref="Rounds"/> = the final) and slot.
/// Position (r, s) is fought between the winners of (r-1, 2s) and (r-1, 2s+1); round 0 is the seeds.
/// An empty side is a walkover: the other side goes through without a fight.
/// </summary>
public static class PrompterBracket
{
    /// <summary>The smallest power of two that holds everyone. One fighter needs no bracket at all.</summary>
    public static int Size(int fighters)
    {
        var size = 1;
        while (size < fighters)
        {
            size *= 2;
        }

        return size;
    }

    public static int Rounds(int size) => (int)Math.Log2(size);

    /// <summary>
    /// Lays the (already shuffled) fighters into opening positions. Byes are spread so every
    /// opening pair has at least one real fighter: the top half goes in the even slots, the rest
    /// fill the odd ones, and whatever is left over is a bye.
    /// </summary>
    public static List<Guid?> Seed(IReadOnlyList<Guid> shuffled)
    {
        var size = Size(shuffled.Count);
        var slots = new Guid?[size];

        if (size == 1)
        {
            slots[0] = shuffled.Count == 1 ? shuffled[0] : null;
            return slots.ToList();
        }

        var half = size / 2;
        for (var i = 0; i < half; i++)
        {
            slots[2 * i] = i < shuffled.Count ? shuffled[i] : null;
            slots[2 * i + 1] = half + i < shuffled.Count ? shuffled[half + i] : null;
        }

        return slots.ToList();
    }

    /// <summary>Who came out of position (r, s).</summary>
    public static BracketSlot WinnerOf(PrompterRound round, int bracketRound, int slot)
    {
        if (bracketRound == 0)
        {
            return slot < round.Seeds.Count ? BracketSlot.Of(round.Seeds[slot]) : BracketSlot.Of(null);
        }

        var (a, b) = FightersOf(round, bracketRound, slot);
        if (!a.Known || !b.Known)
        {
            return BracketSlot.Unknown;
        }

        // A walkover: nobody to fight, so whoever is there goes through.
        if (a.Player is null || b.Player is null)
        {
            return BracketSlot.Of(a.Player ?? b.Player);
        }

        var match = Find(round, bracketRound, slot, MatchKind.Bracket);
        return match is { Decided: true } ? BracketSlot.Of(match.WinnerId) : BracketSlot.Unknown;
    }

    public static (BracketSlot A, BracketSlot B) FightersOf(PrompterRound round, int bracketRound, int slot) =>
        (WinnerOf(round, bracketRound - 1, 2 * slot), WinnerOf(round, bracketRound - 1, 2 * slot + 1));

    /// <summary>
    /// The third-place match's fighters: both semifinal losers, once both semis were real fights
    /// that have been decided. Null if there is no such match to play.
    /// </summary>
    public static (Guid A, Guid B)? ThirdPlaceFighters(PrompterRound round)
    {
        var rounds = Rounds(round.Seeds.Count);
        if (rounds < 2)
        {
            return null;
        }

        var semiA = Find(round, rounds - 1, 0, MatchKind.Bracket);
        var semiB = Find(round, rounds - 1, 1, MatchKind.Bracket);
        return semiA?.LoserId is { } a && semiB?.LoserId is { } b ? (a, b) : null;
    }

    public static PrompterMatch? Find(PrompterRound round, int bracketRound, int slot, MatchKind kind) =>
        round.Matches.FirstOrDefault(m => m.BracketRound == bracketRound && m.Slot == slot && m.Kind == kind);

    /// <summary>The order fights are shown in: round by round, and the third-place match before the final.</summary>
    public static IEnumerable<PrompterMatch> PlayOrder(PrompterRound round) =>
        round.Matches
            .OrderBy(m => m.BracketRound)
            .ThenBy(m => m.Kind == MatchKind.ThirdPlace ? 0 : 1)
            .ThenBy(m => m.Slot);

    /// <summary>The fight on screen now: the first one the host has not moved past.</summary>
    public static PrompterMatch? Current(PrompterRound round) =>
        round.Stage == PrompterStage.Fighting ? PlayOrder(round).FirstOrDefault(m => !m.Closed) : null;

    /// <summary>
    /// Where everyone finished. The champion is 1st and the final's loser 2nd; the third-place
    /// match decides 3rd and 4th, or if there was none, every semifinal loser is 3rd. Earlier
    /// losers share a place by the round they went out in — quarterfinal losers are all 5th.
    /// </summary>
    public static Dictionary<Guid, int> Placements(PrompterRound round)
    {
        var placements = new Dictionary<Guid, int>();
        var size = round.Seeds.Count;
        if (size == 0)
        {
            return placements;
        }

        var rounds = Rounds(size);
        var thirdPlace = round.Matches.FirstOrDefault(m => m.Kind == MatchKind.ThirdPlace && m.Decided);

        foreach (var match in round.Matches.Where(m => m.Kind == MatchKind.Bracket))
        {
            if (match.LoserId is not { } loser)
            {
                continue;
            }

            placements[loser] = match.BracketRound switch
            {
                var r when r == rounds => 2,
                var r when r == rounds - 1 => 3,
                var r => size / (1 << r) + 1,
            };
        }

        if (thirdPlace is { WinnerId: { } bronze })
        {
            placements[bronze] = 3;
            if (thirdPlace.LoserId is { } fourth)
            {
                placements[fourth] = 4;
            }
        }

        if (WinnerOf(round, rounds, 0) is { Known: true, Player: { } champion })
        {
            placements[champion] = 1;
        }

        return placements;
    }

    /// <summary>"Final", "Semifinals", "Quarterfinals", or "Round of 16" and up.</summary>
    public static string RoundName(int bracketRound, int rounds, MatchKind kind = MatchKind.Bracket)
    {
        if (kind == MatchKind.ThirdPlace)
        {
            return "Third-place match";
        }

        return (rounds - bracketRound) switch
        {
            0 => "Final",
            1 => "Semifinals",
            2 => "Quarterfinals",
            var fromFinal => $"Round of {2 << fromFinal}",
        };
    }
}
