namespace DataAccess;

/// <summary>
/// Distance-based scoring, and the single place to retune how generous the game feels.
/// </summary>
public static class Scoring
{
    /// <summary>What a dead-on guess is worth.</summary>
    public const int MaxPoints = 100;

    /// <summary>Being this far off (or further) is worth nothing at all.</summary>
    private const double ZeroAt = 50;

    /// <summary>
    /// Quadratic falloff, 100 × (1 − d/50)², with a linear floor of (50 − d) underneath it.
    /// The quadratic makes nailing it worth far more than being close; the floor guarantees that
    /// every single point closer is worth strictly more, all the way out — on its own the
    /// quadratic flattens to under a point per step past about 38 off.
    /// d=0 → 100, d=5 → 81, d=10 → 64, d=20 → 36, d=30 → 20, d=40 → 10, d=49 → 1, d≥50 → 0.
    /// </summary>
    public static int Points(int actual, int guess)
    {
        var distance = Math.Abs(actual - guess);
        if (distance >= ZeroAt)
        {
            return 0;
        }

        var closeness = 1 - distance / ZeroAt;
        var quadratic = (int)Math.Round(MaxPoints * closeness * closeness);
        var floor = (int)ZeroAt - distance;
        return Math.Max(quadratic, floor);
    }

    /// <summary>Flavour text for the reveal. Points come from the curve, not from this.</summary>
    public static string Verdict(int distance) => distance switch
    {
        <= 1 => "Bullseye",
        <= 4 => "Nailed it",
        <= 10 => "Close",
        <= 20 => "In the ballpark",
        <= 35 => "Same neighbourhood",
        _ => "Way off",
    };

    /// <summary>
    /// The clue giver's share: the mean of what their guessers earned. A clue that lands for
    /// everyone pays as well as guessing it yourself; a clue that lands for nobody pays nothing.
    /// </summary>
    public static int ClueGiverPoints(IReadOnlyCollection<int> guesserPoints) =>
        guesserPoints.Count == 0 ? 0 : (int)Math.Round(guesserPoints.Average());

    // --- catch-up -----------------------------------------------------

    /// <summary>How far behind counts as behind.</summary>
    public const int CatchUpGap = 100;

    /// <summary>What a trailing player's points are multiplied by for the round.</summary>
    public const double CatchUpMultiplier = 1.5;

    /// <summary>
    /// Behind means a strict majority of the *others* are at least <see cref="CatchUpGap"/>
    /// ahead. One runaway leader does not trigger it; the field pulling away does.
    /// </summary>
    public static bool IsBehind(int score, IEnumerable<int> otherScores)
    {
        var others = otherScores.ToList();
        if (others.Count == 0)
        {
            return false;
        }

        var ahead = others.Count(other => other - score >= CatchUpGap);
        return ahead * 2 > others.Count;
    }

    public static int Boost(int points) => (int)Math.Round(points * CatchUpMultiplier);
}
