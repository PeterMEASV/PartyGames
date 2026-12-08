namespace DataAccess.Games.Impostor;

/// <summary>
/// The shape of the answer. On its own this is not always enough — "a few words" tells the
/// impostor nothing — so most prompts also carry a <see cref="Prompt.Subject"/>.
/// </summary>
public enum AnswerFormat
{
    /// <summary>Someone in this room.</summary>
    Name,

    /// <summary>A number.</summary>
    Number,

    /// <summary>A few emoji.</summary>
    Emoji,

    /// <summary>A few words.</summary>
    Text,
}

/// <summary>
/// One question. <paramref name="Subject"/> is what the impostor is told they are naming —
/// "a food", "a number of hours" — enough to be in the right ballpark, not enough to guess the
/// question. Null falls back to the bare format.
/// </summary>
public sealed record Prompt(
    string Text,
    string Pack,
    AnswerFormat Format,
    string? Subject = null,
    int EmojiCount = 3);

public sealed record PromptPack(string Id, string Name, string Description, bool DefaultOn);

public static class ImpostorPacks
{
    public const string Likely = "likely";
    public const string Numbers = "numbers";
    public const string Emoji = "emoji";
    public const string Confessions = "confessions";
    public const string Favourites = "favourites";
    public const string Unhinged = "unhinged";

    public static readonly IReadOnlyList<PromptPack> All =
    [
        new(Likely, "Most likely to", "Point at whoever fits. Answer with a name.", DefaultOn: true),
        new(Numbers, "By the numbers", "How many, how often, how long. Answer with a number.", DefaultOn: true),
        new(Emoji, "Emoji", "Say it in emoji and let them interpret.", DefaultOn: true),
        new(Confessions, "Confessions", "Small truths in a few words.", DefaultOn: true),
        new(Favourites, "Favourites", "Picks, preferences and hills to die on.", DefaultOn: true),
        new(Unhinged, "Unhinged", "Adult questions — sex, drinking and bad decisions.", DefaultOn: false),
    ];

    public static readonly IReadOnlySet<string> DefaultIds =
        All.Where(p => p.DefaultOn).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);

    public static bool IsKnown(string id) => All.Any(p => p.Id == id);
}

/// <summary>
/// The prompt catalogue. Everyone in the room is asked the same one; the impostor is shown only
/// <see cref="HintFor"/>.
/// </summary>
public static class ImpostorPrompts
{
    public static readonly IReadOnlyList<Prompt> All =
    [
        // "The name of someone in this room" already says everything; no subject needed.
        ..In(ImpostorPacks.Likely, AnswerFormat.Name,
            "Who is most likely to survive a zombie apocalypse?",
            "Who is most likely to become famous?",
            "Who is most likely to forget their own birthday?",
            "Who is most likely to cry at an advert?",
            "Who is most likely to start an argument in a group chat?",
            "Who is most likely to move abroad on a whim?",
            "Who is most likely to get lost in their own neighbourhood?",
            "Who is most likely to adopt seven cats?",
            "Who is most likely to become a millionaire?",
            "Who is most likely to be late to their own wedding?",
            "Who is most likely to win a fight against a goose?",
            "Who is most likely to fall asleep at a party?",
            "Who is most likely to become a conspiracy theorist?",
            "Who is most likely to eat something off the floor?",
            "Who is most likely to run a marathon without training?",
            "Who is most likely to be recognised by a barista?",
            "Who is most likely to start a podcast nobody asked for?",
            "Who would you trust with your phone unlocked?",
            "Who is most likely to survive a week without the internet?",
            "Who is most likely to become the boss of everyone here?"),

        // The unit matters: guessing 400 when everyone else says 6 is caught for the wrong reason.
        ..About(ImpostorPacks.Numbers, AnswerFormat.Number,
            ("How many hours did you sleep last night?", "a number of hours"),
            ("How many unread messages are on your phone right now?", "a number of messages"),
            ("How many times have you moved house?", "a number of times"),
            ("How many countries have you been to?", "a number of countries"),
            ("How many hours a day are you on your phone?", "a number of hours"),
            ("How many cups of tea or coffee do you drink in a day?", "a number of cups"),
            ("How many people could you name in your street?", "a number of people"),
            ("How many times a week do you cook from scratch?", "a number of times a week"),
            ("How many apps are on your home screen?", "a number of apps"),
            ("How many hours could you talk about your favourite thing?", "a number of hours"),
            ("How many minutes are you usually late by?", "a number of minutes"),
            ("How many photos did you take last week?", "a number of photos"),
            ("How many pairs of shoes do you own?", "a number of pairs of shoes"),
            ("How many times have you rewatched your comfort show?", "a number of times"),
            ("How many browser tabs are open right now?", "a number of browser tabs"),
            ("How many alarms do you set in the morning?", "a number of alarms"),
            ("How old were you when you first cooked a meal alone?", "an age in years"),
            ("How many days could you last on a desert island?", "a number of days"),
            ("How many pounds would it take for you to shave your head?", "an amount in pounds"),
            ("How many hours of notice do you need before a social event?", "a number of hours")),

        // Emoji are open to interpretation, so the count is hint enough.
        ..In(ImpostorPacks.Emoji, AnswerFormat.Emoji,
            "Three emoji for how you feel on a Monday morning.",
            "Three emoji for being stuck in a lift with your boss.",
            "Three emoji for your last holiday.",
            "Three emoji for how your week is going.",
            "Three emoji for finding out plans were cancelled.",
            "Three emoji for your relationship with cooking.",
            "Three emoji for the last text you sent.",
            "Three emoji for a family dinner.",
            "Three emoji for how you feel about mornings.",
            "Three emoji for your ideal Friday night.",
            "Three emoji for public transport.",
            "Three emoji for the last time you were properly nervous.",
            "Three emoji for how you handle stress.",
            "Three emoji for your taste in music.",
            "Three emoji for being the first to arrive at a party.",
            "Three emoji for your last trip to the dentist.",
            "Three emoji for how you feel about camping.",
            "Three emoji for the group chat you mute the most."),

        ..About(ImpostorPacks.Confessions, AnswerFormat.Text,
            ("What is the last thing you searched for?", "a search"),
            ("What is a small thing that annoys you far too much?", "an annoyance"),
            ("What is something you pretend to enjoy?", "something people enjoy"),
            ("What is the worst advice you have ever taken?", "a piece of advice"),
            ("What is something you have never admitted to your family?", "a confession"),
            ("What is a skill you claim to have but really do not?", "a skill"),
            ("What is the pettiest reason you have held a grudge?", "a reason"),
            ("What would your autobiography be called?", "a book title"),
            ("What is a rule you break constantly?", "a rule"),
            ("What is something you are secretly proud of?", "an achievement"),
            ("What is the strangest thing in your fridge right now?", "something in a fridge"),
            ("What is something you would be embarrassed to be caught doing?", "an activity"),
            ("What is a lie you tell all the time?", "a lie"),
            ("What is the last thing that made you genuinely laugh?", "something funny"),
            ("What is something everyone else seems to like and you do not?", "a popular thing"),
            ("What is your most irrational fear?", "a fear"),
            ("What is the worst gift you have ever received?", "a gift"),
            ("What is a habit you would like to break?", "a habit")),

        ..About(ImpostorPacks.Favourites, AnswerFormat.Text,
            ("What is the best meal you have had this year?", "a meal"),
            ("What is your hill to die on?", "an opinion"),
            ("What is the best thing you own for under ten pounds?", "a cheap thing you own"),
            ("What film would you happily watch right now?", "a film"),
            ("What is the best place you have ever slept?", "a place"),
            ("What is your go-to karaoke song?", "a song"),
            ("What is the most useful thing you have ever been taught?", "something you were taught"),
            ("What is the best smell in the world?", "a smell"),
            ("What is the one food you could never give up?", "a food"),
            ("What is your favourite way to waste an afternoon?", "an activity"),
            ("What is the best advice you have been given?", "a piece of advice"),
            ("What sound do you find weirdly satisfying?", "a sound"),
            ("What is the best season and why is it that one?", "a season"),
            ("What would you order as a last meal?", "a meal"),
            ("What is the best thing about where you live?", "something about where you live"),
            ("What is your favourite thing to do alone?", "an activity"),
            ("What is the most beautiful place you have been?", "a place"),
            ("What is the best decision you made this year?", "a decision")),

        // Off unless the host switches it on. Formats are mixed here on purpose.
        ..In(ImpostorPacks.Unhinged, AnswerFormat.Name,
            "Who is most likely to get thrown out of a bar?",
            "Who is most likely to text an ex at 3am?",
            "Who is most likely to have a secret dating profile?",
            "Who is most likely to be arrested on a night out?",
            "Who is most likely to have lied about their body count?",
            "Who is most likely to get a tattoo they regret?",
            "Who is most likely to sleep through their own hen or stag do?",
            "Who is most likely to have a wildly specific kink?"),

        ..About(ImpostorPacks.Unhinged, AnswerFormat.Number,
            ("How many drinks before you become a problem?", "a number of drinks"),
            ("How many times have you been properly, regrettably drunk?", "a number of times"),
            ("How many people have seen you cry?", "a number of people"),
            ("How many hours is your worst hangover?", "a number of hours"),
            ("How many dates before you would introduce someone to your friends?", "a number of dates"),
            ("How many times have you left a night out without telling anyone?", "a number of times")),

        ..About(ImpostorPacks.Unhinged, AnswerFormat.Text,
            ("What is the worst thing you have done on a night out?", "a bad decision"),
            ("What is the most embarrassing thing in your search history?", "a search"),
            ("What is a red flag you have happily ignored?", "a red flag"),
            ("What is the worst pickup line that has actually worked on you?", "a pickup line"),
            ("What is something you would only admit after three drinks?", "a confession"),
            ("What is the pettiest reason you have ended a relationship?", "a reason")),
    ];

    public static int CountIn(string pack) => All.Count(p => p.Pack == pack);

    /// <summary>
    /// What the impostor is told: the shape of the answer and roughly what it is about, so they
    /// can be in the right ballpark without being handed the question.
    /// </summary>
    public static string HintFor(Prompt prompt) => prompt.Subject ?? Hint(prompt.Format, prompt.EmojiCount);

    /// <summary>The bare format hint, for prompts with no subject and for rounds played before subjects existed.</summary>
    public static string Hint(AnswerFormat format, int emojiCount) => format switch
    {
        AnswerFormat.Name => "the name of someone in this room",
        AnswerFormat.Number => "a number",
        AnswerFormat.Emoji => $"{Spell(emojiCount)} emoji",
        _ => "a few words",
    };

    public static string Placeholder(AnswerFormat format, int emojiCount) => format switch
    {
        AnswerFormat.Name => "e.g. Sam",
        AnswerFormat.Number => "e.g. 7",
        AnswerFormat.Emoji => string.Concat(Enumerable.Repeat("🙂", Math.Clamp(emojiCount, 1, 5))),
        _ => "Say it in a few words",
    };

    /// <summary>
    /// A prompt from the enabled packs that this room has not used yet. Only once every eligible
    /// prompt has been used does it start repeating.
    /// </summary>
    public static Prompt Pick(Random rng, IReadOnlySet<string> usedTexts, IReadOnlySet<string> enabledPacks)
    {
        var allowed = All.Where(p => enabledPacks.Contains(p.Pack)).ToList();
        if (allowed.Count == 0)
        {
            // A room cannot reach this (the last pack cannot be switched off), but a stale row could.
            allowed = All.Where(p => ImpostorPacks.DefaultIds.Contains(p.Pack)).ToList();
        }

        var fresh = allowed.Where(p => !usedTexts.Contains(p.Text)).ToList();
        var pool = fresh.Count > 0 ? fresh : allowed;
        return pool[rng.Next(pool.Count)];
    }

    private static string Spell(int n) => n switch
    {
        1 => "one",
        2 => "two",
        3 => "three",
        4 => "four",
        5 => "five",
        _ => n.ToString(),
    };

    private static IEnumerable<Prompt> In(string pack, AnswerFormat format, params string[] texts) =>
        texts.Select(t => new Prompt(t, pack, format));

    private static IEnumerable<Prompt> About(
        string pack,
        AnswerFormat format,
        params (string Text, string Subject)[] items) =>
        items.Select(i => new Prompt(i.Text, pack, format, i.Subject));
}
