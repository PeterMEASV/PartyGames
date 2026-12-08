using DataAccess.Models;
using static DataAccess.ThemePacks;

namespace DataAccess;

/// <summary>
/// The spectrum catalogue, grouped into packs. 0 is always the low label, 100 the high label.
/// Every question should read naturally as "name a thing, then place it on this scale".
/// </summary>
public static class Themes
{
    public static readonly IReadOnlyList<Theme> All =
    [
        // Qualified: a bare "Games" here would resolve to the DataAccess.Games namespace.
        ..In(ThemePacks.Games,
            ("How cozy is this game?", "Very cozy", "Pure rage bait"),
            ("How hard is this game?", "Relaxing", "Controller through the wall"),
            ("How long is this game?", "Done in an afternoon", "A second job"),
            ("How good is this movie?", "Unwatchable", "Masterpiece"),
            ("How scary is this movie?", "Family friendly", "Sleep with the lights on"),
            ("How much of a comfort watch is this?", "Stressful", "Warm blanket"),
            ("How bingeable is this show?", "One episode a week", "Whole season tonight"),
            ("How much does this show hold up on a rewatch?", "Once was plenty", "Better every time"),
            ("How quotable is this?", "Nobody quotes it", "Every line is a meme"),
            ("How catchy is this song?", "Forgettable", "Stuck in your head for a week"),
            ("How sad is this song?", "Pure joy", "Ugly crying"),
            ("How good is this on a road trip playlist?", "Skip it", "Windows down, volume up"),
            ("How much does this book need a sequel?", "Leave it alone", "Give me ten more"),
            ("How overhyped is this?", "Deserves more hype", "All hype, no substance"),
            ("How overrated is this?", "Deeply underrated", "Wildly overrated"),
            ("How annoying is this sound?", "Soothing", "Instant headache"),
            ("How good is this as background noise?", "Impossible to ignore", "Perfect background")),

        ..In(Food,
            ("How hot is this food?", "Ice cold", "Melts the plate"),
            ("How spicy is this?", "No heat at all", "Physically dangerous"),
            ("How healthy is this meal?", "Athlete fuel", "Straight to the arteries"),
            ("How good is this on a pizza?", "Ruins it", "Belongs there"),
            ("How good is this for breakfast?", "Wrong time of day", "Perfect morning"),
            ("How good is this as a midnight snack?", "Never", "Ideal"),
            ("How messy is this to eat?", "Fork-and-knife tidy", "Need a shower after"),
            ("How fancy is this food?", "Petrol station", "Michelin star"),
            ("How good is this eaten cold?", "Only warm", "Better cold"),
            ("How much of a hangover cure is this?", "Makes it worse", "Resurrection"),
            ("How divisive is this food?", "Everyone likes it", "Ends friendships"),
            ("How much of a kids' food is this?", "Adults only", "Straight from the lunchbox"),
            ("How much of an acquired taste is this?", "Loved at first bite", "Takes years"),
            ("How good is this dipped in chocolate?", "A crime", "An improvement"),
            ("How much does this need salt?", "Perfect as it is", "Drown it"),
            ("How good is this drink at a party?", "Party killer", "Party starter"),
            ("How British is this?", "Not at all", "Extremely"),
            ("How much does this belong at a barbecue?", "Wrong event", "Barbecue essential")),

        ..In(Animals,
            ("How scary is this animal?", "Would hug it", "Would move countries"),
            ("How cute is this animal?", "Nightmare fuel", "Unbearably cute"),
            ("How good would this animal be as a pet?", "Absolutely not", "Perfect companion"),
            ("How smart is this animal?", "Runs on instinct", "Plotting something"),
            ("How would this animal do in a fight?", "Loses to a leaf", "Undefeated"),
            ("How much does this animal look like it has a job?", "Unemployed", "Middle management"),
            ("How dangerous is this plant?", "Harmless", "Do not touch"),
            ("How nice is this weather?", "Stay inside", "Perfect day"),
            ("How much does this belong in the ocean?", "Land only", "Lives in the sea")),

        ..In(People,
            ("How famous is this person?", "Nobody knows them", "Known on every continent"),
            ("How formal is this outfit?", "Rolled out of bed", "Royal wedding"),
            ("How old does this make you feel?", "Newborn", "Ancient"),
            ("How good is this as a first date?", "Disaster", "Instant second date"),
            ("How annoying is this habit?", "Barely notice", "Deal breaker"),
            ("How much of a red flag is this?", "Green flag", "Run"),
            ("How good is this excuse?", "Nobody buys it", "Airtight"),
            ("How grown-up is this?", "Kid stuff", "Peak adulthood"),
            ("How much of a morning-person thing is this?", "Night owl", "Up at five"),
            ("How good is this as a gift?", "Regifted immediately", "Best gift ever"),
            ("How weird is this as a gift?", "Perfectly normal", "Deeply unsettling"),
            ("How embarrassing is this?", "Nobody cares", "Move to a new town"),
            ("How well would this go down in a job interview?", "Instant rejection", "Hired on the spot"),
            ("How much does this belong in a wedding speech?", "Absolutely not", "The whole speech"),
            ("How much of a dad thing is this?", "Not dad at all", "Peak dad"),
            ("How impressive is this skill at a party?", "Nobody cares", "A crowd gathers"),
            ("How cool does this make you look?", "Deeply uncool", "Effortlessly cool"),
            ("How trustworthy is this?", "Sketchy", "Would lend them money"),
            ("How good a roommate would this be?", "Nightmare", "Dream"),
            ("How much does this need an apology?", "No harm done", "Grovel"),
            ("How romantic is this date idea?", "Strictly platonic", "Wildly romantic"),
            ("How much would you brag about this?", "Keep it quiet", "Tell everyone")),

        ..In(Places,
            ("How loud is this place?", "Silent", "Ears ringing"),
            ("How good is this for a holiday?", "Never again", "Book it now"),
            ("How walkable is this city?", "Need a car", "Never drive"),
            ("How crowded is this place?", "Empty", "Cannot move"),
            ("How good is this as a place to nap?", "Impossible", "Perfect nap"),
            ("How far away does this feel?", "Next door", "Other side of the world"),
            ("How touristy is this?", "Locals only", "Selfie sticks everywhere"),
            ("How good is this as a place to work from?", "Zero focus", "Deep focus")),

        ..In(Objects,
            ("How expensive is this hobby?", "Basically free", "Second mortgage"),
            ("How comfortable is this to sit on?", "Agony", "Never getting up"),
            ("How necessary is this purchase?", "Total impulse buy", "Cannot live without it"),
            ("How useful is this in a zombie apocalypse?", "Dead weight", "Essential"),
            ("How easy is this to lose?", "Never leaves your side", "Gone by lunch"),
            ("How good is this as a weapon?", "Useless", "Terrifying"),
            ("How much does this belong in a museum?", "Bin it", "Behind glass"),
            ("How durable is this?", "Breaks if you look at it", "Outlives you"),
            ("How outdated is this technology?", "Cutting edge", "Museum piece"),
            ("How much does this need instructions?", "Self-explanatory", "Read the manual twice"),
            ("How good is this in an emergency?", "Makes it worse", "Saves the day"),
            ("How much would you trust this to hold your weight?", "Not a chance", "Completely"),
            ("How satisfying is this to use?", "Frustrating", "Deeply satisfying"),
            ("How likely is this to be in a junk drawer?", "Never", "Every junk drawer")),

        ..In(Activities,
            ("How addictive is this?", "Easy to put down", "Cannot stop"),
            ("How likely is this to go wrong?", "Bulletproof", "Doomed from the start"),
            ("How much skill does this take?", "Anyone can do it", "Decades of practice"),
            ("How illegal is this?", "Completely fine", "Serious prison time"),
            ("How good is this at 3am?", "Terrible idea", "Perfect time"),
            ("How good is this for a rainy day?", "Needs sun", "Made for rain"),
            ("How tiring is this?", "Effortless", "Bed for a week"),
            ("How well does this go on a first try?", "Beginner disaster", "A natural"),
            ("How boring is this?", "Riveting", "Watching paint dry"),
            ("How much fun is this alone?", "Needs a crowd", "Better alone"),
            ("How good is this as a team-building activity?", "Team destroying", "Team building"),
            ("How good is this as a workout?", "Not exercise", "Full-body burn"),
            ("How likely is this to end up on the internet?", "Nobody films this", "Viral"),
            ("How risky is this?", "Totally safe", "Sign a waiver"),
            ("How much of a summer thing is this?", "Deep winter", "Peak summer"),
            ("How much does this need a plan?", "Wing it", "Spreadsheet"),
            ("How good is this as a hangover activity?", "Absolutely not", "Exactly right")),

        ..In(Words,
            ("How useful is this superpower?", "Completely useless", "Breaks the universe"),
            ("How guilty is this pleasure?", "Zero shame", "Never admit it out loud"),
            ("How hard is this to pronounce?", "Rolls off the tongue", "Nobody agrees on it"),
            ("How much does this sound like a made-up word?", "Real word", "Made up on the spot"),
            ("How good is this as a band name?", "Terrible", "Sold-out tour"),
            ("How much does this sound like a villain?", "Hero", "Villain"),
            ("How good is this as a password?", "Hacked instantly", "Unbreakable"),
            ("How likely is this to be haunted?", "Not haunted", "Definitely haunted"),
            ("How much does this sound like a spell?", "Normal word", "Wizard"),
            ("How good is this as a baby name?", "Poor child", "Lovely"),
            ("How much does this belong in a fantasy novel?", "Modern day", "Straight from Middle-earth"),
            ("How much does this sound like a medicine?", "Not at all", "Ask your doctor"),
            ("How much does this deserve its own holiday?", "No", "National holiday"),
            ("How likely is this to be a conspiracy?", "Boring truth", "They don't want you to know"),
            ("How much does this sound like a startup?", "Old-fashioned business", "Disrupting the industry"),
            ("How much does this belong on a T-shirt?", "Nobody wears that", "Best-selling shirt"),
            ("How much does this feel like a Monday?", "Friday", "Monday"),
            ("How much would this improve with a hat?", "Worse with a hat", "Needs a hat"),
            ("How likely is this to be someone's tattoo?", "Nobody's", "Very common tattoo"),
            ("How good is this as a pet's name?", "Confuses the cat", "Perfect"),
            ("How chaotic is this?", "Orderly", "Pure chaos"),
            ("How much does this feel like a fever dream?", "Grounded", "Fever dream"),
            ("How mysterious is this?", "An open book", "Deeply mysterious"),
            ("How lucky is this?", "Cursed", "Blessed"),
            ("How much does this deserve a statue?", "Forgettable", "Statue in the square"),
            ("How likely is this to be the name of a boat?", "Never", "Definitely a boat"),
            ("How good is this as a superhero name?", "Sidekick at best", "Iconic"),
            ("How much does this sound like a cheese?", "Not a cheese", "Definitely a cheese"),
            ("How much does this belong in a horror film?", "Rom-com", "Final scene of a horror film")),

        ..In(Unhinged,
            ("How good is this as a safe word?", "Would never stop anything", "Ends it instantly"),
            ("How likely is this to get you thrown out of a bar?", "Bartender's favourite", "Banned for life"),
            ("How much does this sound like a sex position?", "Furniture", "Definitely a position"),
            ("How bad is this as a pickup line?", "It actually works", "Restraining order"),
            ("How much would you regret this after six drinks?", "No regrets", "Delete the group chat"),
            ("How horny is this?", "Church", "Unspeakably"),
            ("How much should you lead with this on a first date?", "Save it for marriage", "Open with it"),
            ("How much does this sound like a drug?", "Vitamin", "Street name"),
            ("How likely is this to end in a threesome?", "Never", "Inevitable"),
            ("How much of a walk of shame is this?", "Head held high", "Sunglasses at 7am"),
            ("How much would your mother disapprove of this?", "She would frame it", "Disowned"),
            ("How much does this sound like an OnlyFans name?", "LinkedIn", "Top one percent"),
            ("How much does this belong in a strip club?", "Library", "Main stage"),
            ("How likely is this to be someone's kink?", "Nobody's", "There is a subreddit"),
            ("How bad is this as a place for a tattoo?", "Forearm", "Never show anyone"),
            ("How much does this sound like a euphemism?", "Just a word", "Definitely about sex"),
            ("How hungover does this sound?", "Fresh as a daisy", "Call an ambulance"),
            ("How much does this belong in a divorce filing?", "Harmless", "Exhibit A"),
            ("How much of a 3am text is this?", "Sent at noon", "Only ever at 3am"),
            ("How likely is this to get you arrested at a festival?", "Encouraged", "Handcuffs"),
            ("How much does this sound like a sex toy?", "Kitchen utensil", "Sold in that shop"),
            ("How much does this deserve to be a drinking-game rule?", "Nobody drinks", "Everyone drinks"),
            ("How bad is this to say in bed?", "Encouraged", "Instant mood killer"),
            ("How much does this sound like a porn title?", "Documentary", "Award-winning"),
            ("How much would you do this for a thousand pounds?", "Not for a million", "Where do I sign"),
            ("How illegal is this in Vegas?", "Encouraged", "Even Vegas says no"),
            ("How likely is this to be in your search history?", "Never", "Clear the history"),
            ("How much of a bad influence is this?", "Youth pastor", "Peer pressure incarnate"),
            ("How much does this sound like a stripper name?", "Accountant", "Headliner"),
            ("How much does this belong at a bachelor party?", "Baby shower", "Vegas weekend"),
            ("How likely is this to get you slapped?", "A hug", "Deserved it"),
            ("How much would you do this on a dare?", "No dare is enough", "Already doing it"),
            ("How dirty does this sound out of context?", "Innocent", "Filthy"),
            ("How much does this belong on a hen night?", "Book club", "Peak hen night"),
            ("How bad a wingman is this?", "Closes the deal", "Ruins your night"),
            ("How much of a red flag is this on a dating profile?", "Swipe right", "Block and report"),
            ("How fast does this get you uninvited from Christmas?", "Pass the potatoes", "Never again"),
            ("How much does this belong in a confession booth?", "Nothing to confess", "Several Hail Marys")),
    ];

    /// <summary>How many spectrums each pack holds, for the lobby to show next to its switch.</summary>
    public static int CountIn(string pack) => All.Count(t => t.Pack == pack);

    /// <summary>
    /// A theme from the enabled packs that this room has not played yet. Only once every eligible
    /// theme has been used does it start repeating, so a long game never shows the same spectrum
    /// twice while there is anything fresh left.
    /// </summary>
    public static Theme Pick(Random rng, IReadOnlySet<string> usedQuestions, IReadOnlySet<string> enabledPacks)
    {
        var allowed = All.Where(t => enabledPacks.Contains(t.Pack)).ToList();
        if (allowed.Count == 0)
        {
            // A room cannot actually reach this (the last pack cannot be switched off), but a
            // stale row could. Falling back to the defaults beats crashing a round.
            allowed = All.Where(t => ThemePacks.DefaultIds.Contains(t.Pack)).ToList();
        }

        var fresh = allowed.Where(t => !usedQuestions.Contains(t.Question)).ToList();
        var pool = fresh.Count > 0 ? fresh : allowed;
        return pool[rng.Next(pool.Count)];
    }

    private static IEnumerable<Theme> In(string pack, params (string Question, string Low, string High)[] items) =>
        items.Select(i => new Theme(i.Question, i.Low, i.High, pack));
}
