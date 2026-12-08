namespace DataAccess.Games.Prompter;

public enum GenerationTarget
{
    /// <summary>A player's idea (or fighter), from their answers.</summary>
    Entry,

    /// <summary>A tournament fight between two fighters.</summary>
    Fight,
}

/// <summary>
/// One attempt to make an entry's idea or picture, or a fight. Stale once the thing's generation
/// number moves on. <see cref="Id"/> is the entry's or the match's id, by <see cref="Target"/>.
/// </summary>
public sealed record GenerationJob(string RoomCode, long Id, int Generation, GenerationTarget Target = GenerationTarget.Entry);

/// <summary>
/// Where the game hands off generation work. The game service only enqueues, inside its locked
/// transaction; whoever implements this does the slow part outside any lock and reports back
/// through <see cref="PrompterGameService.BeginGenerationAsync"/> and
/// <see cref="PrompterGameService.CompleteGenerationAsync"/>.
/// </summary>
public interface IPrompterGenerationQueue
{
    void Enqueue(GenerationJob job);
}

/// <summary>Everything the writer and the illustrator need, copied out of the room while it was locked.</summary>
public sealed record GenerationRequest(
    GenerationJob Job,
    GenerationKind Kind,
    string ThemeTitle,
    IReadOnlyList<string> Questions,
    IReadOnlyList<string> Answers,
    // The idea a reroll is replacing, so the writer can steer away from it.
    string? PreviousIdea,
    // For an image-only retry: the brief the idea already came with.
    string? ExistingImagePrompt);

public sealed record GeneratedIdea(string Title, string Description, string ImagePrompt);

/// <summary>One side of a fight, as the writer sees it.</summary>
public sealed record FighterBrief(Guid PlayerId, string PlayerName, string Title, string Description, IReadOnlyList<string> Answers);

/// <summary>Everything the fight writer needs, copied out of the room while it was locked.</summary>
public sealed record FightRequest(
    GenerationJob Job,
    string ThemeTitle,
    // "Semifinals", "Final", "Third-place match" — the writer can play up the stakes.
    string Stage,
    FighterBrief A,
    FighterBrief B);

/// <summary>
/// A written fight. The story stops at the decisive moment without saying who won — the room
/// votes on that. <see cref="AiPick"/> is the writer's own call, kept back to break a tied vote.
/// </summary>
public sealed record GeneratedFight(string Title, string Story, string ImagePrompt, Guid AiPick, string Verdict);

public sealed record FightOutcome(GeneratedFight? Fight, GeneratedImage? Image, string? Failure);

public sealed record GeneratedImage(string MimeType, byte[] Data);

/// <summary>
/// What came back. The idea and the picture fail separately: an idea without a picture is still
/// worth showing, and the picture alone can be retried.
/// </summary>
public sealed record GenerationOutcome(
    GeneratedIdea? Idea,
    GeneratedImage? Image,
    // In words fit for the player.
    string? Failure);
