namespace DataAccess;

/// <summary>A group of spectrums the host can switch on or off for a room.</summary>
public sealed record ThemePack(string Id, string Name, string Description, bool DefaultOn);

public static class ThemePacks
{
    public const string Games = "games";
    public const string Food = "food";
    public const string Animals = "animals";
    public const string People = "people";
    public const string Places = "places";
    public const string Objects = "objects";
    public const string Activities = "activities";
    public const string Words = "words";
    public const string Unhinged = "unhinged";

    public static readonly IReadOnlyList<ThemePack> All = new List<ThemePack>
    {
        new(Games, "Games & media", "Games, films, shows and songs.", DefaultOn: true),
        new(Food, "Food & drink", "What is on the plate and in the glass.", DefaultOn: true),
        new(Animals, "Animals & nature", "Creatures, plants and weather.", DefaultOn: true),
        new(People, "People & life", "Habits, dates, gifts and red flags.", DefaultOn: true),
        new(Places, "Places & travel", "Cities, holidays and where to nap.", DefaultOn: true),
        new(Objects, "Objects & tech", "Things you own, break and lose.", DefaultOn: true),
        new(Activities, "Activities", "Things to do, and whether you should.", DefaultOn: true),
        new(Words, "Words & nonsense", "Band names, spells, boats and cheese.", DefaultOn: true),
        new(Unhinged, "Unhinged", "Adult questions — sex, drinking and bad decisions.", DefaultOn: false),
    };

    public static readonly IReadOnlySet<string> DefaultIds =
        All.Where(p => p.DefaultOn).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);

    public static bool IsKnown(string id) => All.Any(p => p.Id == id);
}
