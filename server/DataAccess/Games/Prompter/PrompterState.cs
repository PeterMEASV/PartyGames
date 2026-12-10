namespace DataAccess.Games.Prompter;

/// <summary>How a Prompter game is played. Chosen in the lobby.</summary>
public enum PrompterMode
{
    /// <summary>Free for all: everyone presents, everyone votes, a point per vote.</summary>
    Ffa,

    /// <summary>Everyone makes a fighter; the fighters meet in a bracket. Placements, no points.</summary>
    Tournament,
}

/// <summary>Where a live round has got to. The room's own phase covers Lobby/Playing/Reveal/Finished.</summary>
public enum PrompterStage
{
    /// <summary>Everyone answers the three questions and gets their idea made.</summary>
    Creating,

    /// <summary>One player at a time shows the room what they got.</summary>
    Presenting,

    /// <summary>FFA: everyone votes for the best idea that is not their own.</summary>
    Voting,

    /// <summary>Tournament: the bracket, one fight at a time.</summary>
    Fighting,
}

public enum EntryStatus
{
    /// <summary>The writer and the illustrator are working on it, outside any room lock.</summary>
    Generating,

    /// <summary>There is an idea to show. The picture may still be missing if only it failed.</summary>
    Ready,

    /// <summary>The idea itself could not be made. Retrying is free.</summary>
    Failed,
}

/// <summary>What the next generation for an entry is meant to produce.</summary>
public enum GenerationKind
{
    /// <summary>A new idea, and a picture of it.</summary>
    Full,

    /// <summary>Keep the idea, draw the picture again — for when only the picture failed.</summary>
    ImageOnly,
}

public sealed class PrompterEntry
{
    public required long Id { get; init; }
    public required Guid PlayerId { get; init; }

    /// <summary>Their name when they made it, so it can still be credited after they leave.</summary>
    public string? PlayerName { get; init; }

    public required string Answer1 { get; set; }
    public required string Answer2 { get; set; }
    public required string Answer3 { get; set; }

    public EntryStatus Status { get; set; } = EntryStatus.Generating;
    public GenerationKind PendingKind { get; set; } = GenerationKind.Full;

    /// <summary>Bumped on every new attempt; a result for an older one is discarded.</summary>
    public int Generation { get; set; } = 1;

    public DateTimeOffset GenerationStartedAt { get; set; }

    /// <summary>The one reroll is spent. A rerolled idea is final: it locks in as soon as it is ready.</summary>
    public bool Rerolled { get; set; }

    public bool Locked { get; set; }

    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? ImagePrompt { get; set; }

    /// <summary>Null while there is no picture, including when only the picture failed.</summary>
    public Guid? ImageId { get; set; }

    public string? PreviousIdea { get; set; }

    /// <summary>Why the last attempt went wrong, in words fit for the player.</summary>
    public string? Failure { get; set; }

    public int? PresentOrder { get; set; }

    /// <summary>The presenter has taken the idea out from behind its intro card.</summary>
    public bool Shown { get; set; }

    public bool Presented { get; set; }

    public IReadOnlyList<string> Answers => [Answer1, Answer2, Answer3];

    public bool HasIdea => Title is not null && Description is not null;

    /// <summary>The idea exists but its picture does not, and nothing is being drawn.</summary>
    public bool ImageMissing => Status == EntryStatus.Ready && ImageId is null;
}

public sealed class PrompterVote
{
    public required long Id { get; init; }
    public required Guid VoterId { get; init; }

    /// <summary>Null when the host closed voting before this player voted.</summary>
    public required Guid? TargetId { get; init; }

    public bool Skipped => TargetId is null;
}

public sealed class PrompterRound
{
    public required long Id { get; init; }
    public required int Number { get; init; }
    public required string ThemeId { get; init; }
    public required string ThemeTitle { get; init; }
    public required IReadOnlyList<string> Questions { get; init; }

    public PrompterMode Mode { get; init; } = PrompterMode.Ffa;

    public PrompterStage Stage { get; set; } = PrompterStage.Creating;

    /// <summary>The entries still in play: everyone's who is still in the room.</summary>
    public List<PrompterEntry> Entries { get; init; } = new();

    /// <summary>
    /// Entries by players who have left. Out of the game, but kept: their name still shows where
    /// they appear, and once the game is over they are back in the record for the gallery.
    /// </summary>
    public List<PrompterEntry> Departed { get; init; } = new();

    /// <summary>The name a player had here, even if they have left since.</summary>
    public string? NameOf(Guid? playerId) =>
        playerId is { } id
            ? (Entries.FirstOrDefault(e => e.PlayerId == id) ?? Departed.FirstOrDefault(e => e.PlayerId == id))?.PlayerName
            : null;
    public List<PrompterVote> Votes { get; init; } = new();

    // --- tournament ---

    /// <summary>The bracket's opening positions, by slot. Null is a bye, or a fighter who left.</summary>
    public List<Guid?> Seeds { get; init; } = new();

    public List<PrompterMatch> Matches { get; init; } = new();

    /// <summary>
    /// The bracket round whose overview the host has moved past (0: none yet). While the fight on
    /// screen belongs to a later round than this, the room is looking at the bracket instead.
    /// </summary>
    public int BracketShown { get; set; }

    /// <summary>Where everyone finished. Filled in when the tournament ends.</summary>
    public Dictionary<Guid, int> Placements { get; init; } = new();

    public PrompterMatch? MatchById(long id) => Matches.FirstOrDefault(m => m.Id == id);

    public PrompterEntry? EntryBy(Guid playerId) => Entries.FirstOrDefault(e => e.PlayerId == playerId);

    public PrompterEntry? EntryById(long id) => Entries.FirstOrDefault(e => e.Id == id);

    public PrompterVote? VoteBy(Guid playerId) => Votes.FirstOrDefault(v => v.VoterId == playerId);

    /// <summary>The entries that go up on screen, in the order they are shown.</summary>
    public IEnumerable<PrompterEntry> Lineup =>
        Entries.Where(e => e.PresentOrder is not null).OrderBy(e => e.PresentOrder);

    /// <summary>Whoever is on now: the first entry in the lineup not yet shown.</summary>
    public PrompterEntry? CurrentPresentation =>
        Stage == PrompterStage.Presenting ? Lineup.FirstOrDefault(e => !e.Presented) : null;

    /// <summary>The entries this player may vote for — everything shown, except their own.</summary>
    public IEnumerable<PrompterEntry> VotableFor(Guid voterId) =>
        Lineup.Where(e => e.PlayerId != voterId);

    /// <summary>How many votes each player's idea drew. Skipped votes count for nobody.</summary>
    public Dictionary<Guid, int> VoteTally()
    {
        var tally = new Dictionary<Guid, int>();
        foreach (var vote in Votes)
        {
            if (vote.TargetId is { } target)
            {
                tally[target] = tally.GetValueOrDefault(target) + 1;
            }
        }

        return tally;
    }
}

public enum MatchKind
{
    Bracket,

    /// <summary>The two semifinal losers, for the last step of the podium.</summary>
    ThirdPlace,
}

/// <summary>One fight in the bracket. Written and painted by the AI; the room votes on the winner.</summary>
public sealed class PrompterMatch
{
    public required long Id { get; init; }
    public required int BracketRound { get; init; }
    public required int Slot { get; init; }
    public required MatchKind Kind { get; init; }

    /// <summary>Null once that fighter's player has left — the other one then goes through.</summary>
    public Guid? FighterA { get; set; }

    public Guid? FighterB { get; set; }

    public EntryStatus Status { get; set; } = EntryStatus.Generating;
    public int Generation { get; set; } = 1;
    public DateTimeOffset GenerationStartedAt { get; set; }

    public string? Title { get; set; }
    public string? Story { get; set; }
    public string? ImagePrompt { get; set; }
    public Guid? ImageId { get; set; }

    /// <summary>Who the AI thinks won. Hidden until the vote is in; breaks a tie.</summary>
    public Guid? AiPick { get; set; }

    public string? Verdict { get; set; }
    public string? Failure { get; set; }

    public bool Decided { get; set; }
    public Guid? WinnerId { get; set; }

    /// <summary>The host has moved on from this fight's result.</summary>
    public bool Closed { get; set; }

    public List<PrompterMatchVote> Votes { get; init; } = new();

    public bool Involves(Guid playerId) => FighterA == playerId || FighterB == playerId;

    public Guid? LoserId =>
        !Decided || FighterA is null || FighterB is null || WinnerId is null
            ? null
            : WinnerId == FighterA ? FighterB : FighterA;

    public PrompterMatchVote? VoteBy(Guid playerId) => Votes.FirstOrDefault(v => v.VoterId == playerId);

    public int VotesFor(Guid? fighter) => fighter is null ? 0 : Votes.Count(v => v.PickId == fighter);
}

public sealed class PrompterMatchVote
{
    public required long Id { get; init; }
    public required Guid VoterId { get; init; }

    /// <summary>Null when the host closed the vote before this player voted.</summary>
    public required Guid? PickId { get; init; }
}

/// <summary>
/// Prompter's slice of a room. Hydrated onto the shared <see cref="Models.Room"/> by the game's
/// own rules, so the shared room layer never has to know it exists.
/// </summary>
public sealed class PrompterState
{
    public PrompterMode Mode { get; set; } = PrompterMode.Ffa;

    public PrompterRound? Round { get; set; }

    /// <summary>Per-player totals for the end-of-game leaderboard. Only loaded once finished.</summary>
    public List<PrompterTally> Tallies { get; init; } = new();

    /// <summary>Tournament: every tournament's final placements, for the medal table. Only loaded once finished.</summary>
    public List<PrompterPlacement> Placements { get; init; } = new();

    /// <summary>Tournament: each tournament's champion, by name. Only loaded once finished.</summary>
    public List<PrompterChampion> Champions { get; init; } = new();

    /// <summary>Every round of the game, first to last, for the gallery. Only loaded once finished.</summary>
    public List<PrompterRound> History { get; init; } = new();
}

public sealed record PrompterChampion(int RoundNumber, string Theme, string Name);

public sealed record PrompterPlacement(int RoundNumber, string Theme, Guid PlayerId, int Place);

/// <summary>End-of-game colour: votes drawn across the game, and rounds won outright.</summary>
public sealed record PrompterTally(Guid PlayerId, int VotesReceived, int RoundsWon);
