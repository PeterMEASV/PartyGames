namespace DataAccess.Games.Prompter;

/// <summary>One round's brief: what everyone is making, and the three things they decide about it.</summary>
public sealed record PrompterTheme(string Id, string Title, string Question1, string Question2, string Question3)
{
    public IReadOnlyList<string> Questions => [Question1, Question2, Question3];
}

/// <summary>
/// The hand-written theme bank. Each theme carries exactly three questions, each answerable in a
/// handful of words. Ids are stable — rounds store them to avoid repeats within a room — so
/// rename the copy freely but never reuse an id for a different theme.
/// </summary>
public static class PrompterThemes
{
    public static readonly IReadOnlyList<PrompterTheme> All =
    [
        new("meal-from-creature",
            "Turn a creature into a fancy meal",
            "Which creature ends up on the plate?",
            "What sides come with it?",
            "How fancy is the restaurant?"),

        new("theme-park",
            "Design a brand-new theme park",
            "What is the park themed around?",
            "What is the main ride?",
            "What is the snack everyone queues for?"),

        new("superhero",
            "Invent a superhero",
            "What is their power?",
            "What is their weakness?",
            "What do they do on their day off?"),

        new("startup",
            "Pitch a startup to investors",
            "What problem does it solve?",
            "Who is the target customer?",
            "What is the catchy slogan?"),

        new("wedding",
            "Plan a wedding",
            "Who or what is getting married?",
            "Where is the venue?",
            "What is the first dance song style?"),

        new("holiday",
            "Invent a new public holiday",
            "What does it celebrate?",
            "What is the traditional food?",
            "What does everyone have to wear?"),

        new("pet",
            "Design the perfect pet",
            "What animal is it mostly?",
            "What weird extra feature does it have?",
            "What does it eat?"),

        new("olympic-sport",
            "Add a sport to the Olympics",
            "What is the sport called?",
            "What equipment do you need?",
            "How do you win?"),

        new("house",
            "Build your dream house",
            "What is it made of?",
            "Where is it located?",
            "What is in the secret room?"),

        new("band",
            "Start a band",
            "What is the band called?",
            "What genre do they play?",
            "What is their stage gimmick?"),

        new("vehicle",
            "Invent a new way to get around",
            "What powers it?",
            "How many people fit?",
            "What is the major design flaw?"),

        new("villain",
            "Create a supervillain",
            "What is their evil plan?",
            "Where is their lair?",
            "Who is their sidekick?"),

        new("cocktail",
            "Mix a signature cocktail",
            "What is the main ingredient?",
            "What is the garnish?",
            "What happens when you drink it?"),

        new("fashion",
            "Launch a fashion collection",
            "What is the main material?",
            "Who is it designed for?",
            "What accessory completes the look?"),

        new("restaurant",
            "Open a themed restaurant",
            "What is the theme?",
            "Who serves the food?",
            "What is the house special?"),

        new("gadget",
            "Invent a kitchen gadget",
            "What does it do?",
            "What does it look like?",
            "What is the safety warning?"),

        new("mascot",
            "Design a sports team mascot",
            "What animal or object is it?",
            "What is its signature move?",
            "Which sport is the team in?"),

        new("vacation",
            "Plan the ultimate vacation",
            "Where are you going?",
            "Who are you travelling with?",
            "What is the main activity?"),

        new("ice-cream",
            "Invent an ice cream flavour",
            "What is the base flavour?",
            "What is mixed into it?",
            "What is the cone made of?"),

        new("monster",
            "Design a movie monster",
            "What is it afraid of?",
            "Where does it live?",
            "What sound does it make?"),

        new("robot",
            "Build a household robot",
            "What chore does it do?",
            "What is its personality?",
            "What does it do when it malfunctions?"),

        new("festival",
            "Organise a music festival",
            "Where is it held?",
            "Who is headlining?",
            "What is the weird rule for attendees?"),

        new("spa",
            "Open a luxury spa",
            "What is the signature treatment?",
            "What is in the relaxation pool?",
            "Who gives the massages?"),

        new("game-show",
            "Create a TV game show",
            "What do contestants compete at?",
            "Who is the host?",
            "What is the grand prize?"),

        new("cake",
            "Bake a showstopper birthday cake",
            "Whose birthday is it?",
            "What shape is the cake?",
            "What is hidden inside?"),

        new("planet",
            "Discover a new planet",
            "What is the landscape like?",
            "Who lives there?",
            "What do they trade with Earth?"),
    ];

    /// <summary>
    /// Tournament mode's bank. Every theme here builds something that can fight — the questions
    /// pin down what it is, what it fights with, and something that will matter in the ring.
    /// </summary>
    public static readonly IReadOnlyList<PrompterTheme> Fighters =
    [
        new("fighter",
            "Build a fighter",
            "What are they?",
            "What is their weapon?",
            "What is their signature move?"),

        new("wrestler",
            "Create a pro wrestler",
            "What is their ring name?",
            "What do they wear into the ring?",
            "What is their finishing move?"),

        new("kaiju",
            "Unleash a giant monster on a city",
            "What is the monster?",
            "Which city does it attack?",
            "What is its secret weakness?"),

        new("mech",
            "Design a battle robot",
            "What is it shaped like?",
            "What is its main weapon?",
            "Who is piloting it?"),

        new("wizard",
            "Enter a wizard duel",
            "What kind of wizard are you?",
            "What is your magic focus?",
            "What is your forbidden spell?"),

        new("knight",
            "Send a champion to the jousting tournament",
            "Who is the knight?",
            "What are they riding?",
            "What is on their shield?"),

        new("gladiator",
            "Send a gladiator into the arena",
            "Who or what is the gladiator?",
            "What armour do they wear?",
            "What gets the crowd cheering?"),

        new("kitchen-brawl",
            "Arm a kitchen for battle",
            "Which appliance is fighting?",
            "What has it been upgraded with?",
            "What is its battle cry?"),

        new("pet-warrior",
            "Turn a pet into a warrior",
            "What animal is it?",
            "What armour does it wear?",
            "What is its special attack?"),

        new("pirate",
            "Captain a pirate ship into battle",
            "Who is the captain?",
            "What is the ship made of?",
            "What fires out of the cannons?"),

        new("martial-artist",
            "Train a martial arts master",
            "Who is the master?",
            "What is their fighting style?",
            "Where did they train?"),

        new("vehicle-battle",
            "Build a battle vehicle",
            "What vehicle did you start with?",
            "What did you bolt onto it?",
            "Who is driving?"),
    ];

    public static PrompterTheme? Find(string id) =>
        All.FirstOrDefault(t => t.Id == id) ?? Fighters.FirstOrDefault(t => t.Id == id);

    /// <summary>
    /// The next theme off a shuffled deck shared by every room, skipping any this room has already
    /// had. Independent random draws clump — the same theme can open game after game — so the deck
    /// deals every theme once before any comes round again, then reshuffles.
    /// </summary>
    public static PrompterTheme Pick(Random random, IReadOnlySet<string> used, PrompterMode mode = PrompterMode.Ffa)
    {
        var deck = mode == PrompterMode.Tournament ? FighterDeck : FfaDeck;
        return deck.Deal(random, used);
    }

    private static readonly Deck FfaDeck = new(All);
    private static readonly Deck FighterDeck = new(Fighters);

    private sealed class Deck(IReadOnlyList<PrompterTheme> bank)
    {
        private readonly Lock _gate = new();
        private readonly List<PrompterTheme> _remaining = [];

        public PrompterTheme Deal(Random random, IReadOnlySet<string> used)
        {
            lock (_gate)
            {
                // A room that has had everything still gets something.
                if (bank.All(t => used.Contains(t.Id)))
                {
                    return bank[random.Next(bank.Count)];
                }

                while (true)
                {
                    if (_remaining.Count == 0)
                    {
                        _remaining.AddRange(bank);
                        random.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_remaining));
                    }

                    var index = _remaining.FindIndex(t => !used.Contains(t.Id));
                    if (index < 0)
                    {
                        // Only themes this room has had are left in this pass: start a fresh one.
                        _remaining.Clear();
                        continue;
                    }

                    var theme = _remaining[index];
                    _remaining.RemoveAt(index);
                    return theme;
                }
            }
        }
    }
}
