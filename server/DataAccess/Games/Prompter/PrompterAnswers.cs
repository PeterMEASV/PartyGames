using System.Text.RegularExpressions;

namespace DataAccess.Games.Prompter;

/// <summary>
/// What counts as a word in an answer. Mirrored exactly in the client's
/// src/games/prompter/game/answers.ts so the counter on screen and the server's verdict agree.
///
/// Spaces are not the only way to join words, so the obvious dodges are closed:
/// <list type="bullet">
/// <item>Punctuation joins count as breaks: <c>zebra-steak_with/fries</c> is four words.</item>
/// <item>Three or more capitalised humps in one run count separately: <c>ZebraSteakFries</c> is
/// three words. Two are let through as one, so names like <c>SpongeBob</c> or <c>McDonalds</c> do
/// not cost a player two words.</item>
/// <item>No single word may be longer than <see cref="MaxWordLength"/> letters, which catches
/// <c>zebrasteakwithfries</c> — real words that long are vanishingly rare.</item>
/// </list>
/// </summary>
public static partial class PrompterAnswers
{
    public const int MaxWords = 5;
    public const int MaxLength = 40;
    public const int MaxWordLength = 16;

    /// <summary>The runs of characters that join words without a space.</summary>
    [GeneratedRegex(@"[\s\-_/\\.,;:+&|~*]+")]
    private static partial Regex Separators();

    /// <summary>A lowercase letter followed by an uppercase one: the seam in CamelCase.</summary>
    [GeneratedRegex(@"(?<=\p{Ll})(?=\p{Lu})")]
    private static partial Regex CamelSeam();

    public static IReadOnlyList<string> Tokens(string answer) =>
        Separators().Split(answer).Where(t => t.Length > 0).ToList();

    public static int WordCount(string answer) =>
        Tokens(answer).Sum(token =>
        {
            var humps = CamelSeam().Split(token).Length;
            return humps >= 3 ? humps : 1;
        });

    /// <summary>The longest run between separators, in characters (code units, as JavaScript counts them).</summary>
    public static int LongestWord(string answer) =>
        Tokens(answer).Select(t => t.Length).DefaultIfEmpty(0).Max();

    /// <summary>Why this answer is not allowed, or null if it is fine.</summary>
    public static string? Problem(string answer)
    {
        if (answer.Length == 0)
        {
            return "Answer all three questions.";
        }

        if (answer.Length > MaxLength)
        {
            return $"Keep each answer under {MaxLength} characters.";
        }

        if (WordCount(answer) > MaxWords)
        {
            return $"\"{answer}\" is too long — {MaxWords} words at most.";
        }

        if (LongestWord(answer) > MaxWordLength)
        {
            return $"\"{answer}\" has a word over {MaxWordLength} letters. Put spaces between your words.";
        }

        return null;
    }
}
