namespace DataAccess;

/// <summary>What the landing page shows for a game, and the limits the lobby enforces.</summary>
public sealed record GameInfo(
    string Id,
    string Name,
    string Tagline,
    string Description,
    int MinPlayers,
    int MaxPlayers,
    bool Available);

/// <summary>
/// The catalogue of games this server hosts. A room belongs to exactly one of these, its hub lives
/// at /hubs/{id}, its code sits under DataAccess/Games/{Name}/ and API/Games/{Name}/, and the client
/// has a matching entry in src/games/registry.ts. Adding a game: see docs/ADDING_A_GAME.md.
/// </summary>
public static class GameCatalog
{
    public const string Procent = "procent";
    public const string Impostor = "impostor";
    public const string Prompter = "prompter";

    public static readonly IReadOnlyList<GameInfo> All =
    [
        new(
            Procent,
            "Quick Procent",
            "One clue. Everyone guesses where it lands.",
            "A secret number on a spectrum, one word from the person who saw it, and everyone else "
            + "guessing how high it was. Free-for-all or in pairs, with packs of questions from cozy "
            + "to unhinged.",
            MinPlayers: 2,
            MaxPlayers: 12,
            Available: true),

        new(
            Impostor,
            "The Impostor",
            "Everyone answers the same question. One of you never saw it.",
            "Everyone gets the same prompt — who is most likely to, how many, three emoji for — "
            + "except one player picked at random, who has to answer blind and bluff their way "
            + "through. Then everyone votes on who was faking it.",
            MinPlayers: 3,
            MaxPlayers: 12,
            Available: true),

        new(
            Prompter,
            "Prompter",
            "Three tiny answers. One unhinged AI masterpiece.",
            "Everyone gets the same theme and answers three questions in five words or fewer. An AI "
            + "turns your answers into the most absurd idea it can, and paints it. Reroll once if you "
            + "dare, then present it to the room and vote for the best — or build fighters and "
            + "settle it in a knockout tournament, which works with just two.",
            MinPlayers: 2,
            MaxPlayers: 12,
            Available: true),
    ];

    public static GameInfo? Find(string id) => All.FirstOrDefault(g => g.Id == id);

    public static bool IsAvailable(string id) => Find(id) is { Available: true };
}
