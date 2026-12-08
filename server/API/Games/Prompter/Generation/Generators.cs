using System.Net;
using System.Text;
using DataAccess.Games.Prompter;

namespace API.Games.Prompter.Generation;

/// <summary>Writes the idea from the answers.</summary>
public interface IIdeaWriter
{
    Task<GeneratedIdea> WriteAsync(GenerationRequest request, CancellationToken cancellationToken);
}

/// <summary>Draws the picture from the idea's brief.</summary>
public interface IIllustrator
{
    Task<GeneratedImage> DrawAsync(string imagePrompt, CancellationToken cancellationToken);
}

/// <summary>Writes a tournament fight between two fighters.</summary>
public interface IFightWriter
{
    Task<GeneratedFight> WriteAsync(FightRequest request, CancellationToken cancellationToken);
}

/// <summary>A generation step that failed, carrying a message fit to show the player.</summary>
public sealed class GenerationFailedException(string playerMessage) : Exception(playerMessage);

/// <summary>
/// Stand-ins that cost nothing and need no keys, for the smoke tests and for trying the game
/// offline. Switched on with Prompter:Generator = fake. Takes a moment, like the real thing, so
/// the in-between states get exercised. Answers starting with "fail" fail on purpose, so tests
/// can reach the retry paths.
/// </summary>
public sealed class FakeIdeaWriter : IIdeaWriter
{
    public async Task<GeneratedIdea> WriteAsync(GenerationRequest request, CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(400), cancellationToken);

        if (request.Answers[0].StartsWith("fail", StringComparison.OrdinalIgnoreCase))
        {
            throw new GenerationFailedException("The fake writer failed on purpose.");
        }

        var take = request.PreviousIdea is null ? "The" : "The Second-Draft";
        var title = $"{take} {request.Answers[0]} Special";
        var description =
            $"A {request.ThemeTitle.ToLowerInvariant()} built around {request.Answers[0]}, "
            + $"with {request.Answers[1]} on the side, served {request.Answers[2]}.";

        return new GeneratedIdea(title, description, $"A picture of {title}.");
    }
}

/// <summary>See <see cref="FakeIdeaWriter"/>. Draws a plain card with the title on it, as an SVG.</summary>
public sealed class FakeIllustrator : IIllustrator
{
    public async Task<GeneratedImage> DrawAsync(string imagePrompt, CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(400), cancellationToken);

        if (imagePrompt.Contains("nopicture", StringComparison.OrdinalIgnoreCase))
        {
            throw new GenerationFailedException("The fake illustrator failed on purpose.");
        }

        var hue = Math.Abs(imagePrompt.GetHashCode()) % 360;
        var svg =
            $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="800" height="600" viewBox="0 0 800 600">
              <rect width="800" height="600" fill="hsl({hue} 60% 45%)"/>
              <text x="400" y="300" font-family="sans-serif" font-size="28" fill="white"
                    text-anchor="middle" dominant-baseline="middle">{WebUtility.HtmlEncode(imagePrompt)}</text>
            </svg>
            """;

        return new GeneratedImage("image/svg+xml", Encoding.UTF8.GetBytes(svg));
    }
}

/// <summary>
/// See <see cref="FakeIdeaWriter"/>. Always picks corner A. A fighter whose answers include
/// "glass jaw" makes the fight fail on purpose, so tests can reach the retry path.
/// </summary>
public sealed class FakeFightWriter : IFightWriter
{
    public async Task<GeneratedFight> WriteAsync(FightRequest request, CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(400), cancellationToken);

        if (new[] { request.A, request.B }.Any(f => f.Answers.Any(a => a.Contains("glass jaw", StringComparison.OrdinalIgnoreCase))))
        {
            throw new GenerationFailedException("The fake fight writer failed on purpose.");
        }

        var title = $"{request.A.Title} vs {request.B.Title}";
        return new GeneratedFight(
            title,
            $"{request.Stage}: {request.A.Title} and {request.B.Title} trade blows until one final swing hangs in the air.",
            $"A picture of {title}.",
            request.A.PlayerId,
            $"{request.A.Title} lands it first.");
    }
}
