using DataAccess.Games.Prompter;
using DataAccess.Models;

namespace API.Games.Prompter;

/// <summary>A fighter as everyone sees them once presenting is over.</summary>
public sealed record FighterDto(Guid PlayerId, string PlayerName, bool IsYou, string Title, string? ImageUrl);

/// <summary>One side of a bracket position: still to be decided, empty (a bye), or a fighter.</summary>
public sealed record BracketSideDto(bool Known, Guid? PlayerId, string? Name);

public sealed record BracketMatchDto(
    BracketSideDto A,
    BracketSideDto B,
    Guid? WinnerId,
    bool Decided,
    bool IsCurrent,
    // A fighter went through without a fight on screen: a bye, or their opponent left.
    bool Walkover);

public sealed record BracketRoundDto(string Name, IReadOnlyList<BracketMatchDto> Matches);

public sealed record FightDto(
    long Id,
    // "Semifinals", "Final", "Third-place match"
    string Stage,
    FighterDto? A,
    FighterDto? B,
    // 'Generating' | 'Ready' | 'Failed'
    string Status,
    string? Title,
    string? Story,
    string? ImageUrl,
    string? Failure,
    bool YouAreFighting,
    bool CanVote,
    Guid? YourPick,
    int VotesIn,
    int VotesExpected,
    bool Decided,
    // From here down: only once decided, so nothing tips the vote.
    Guid? WinnerId,
    string? WinnerName,
    int? VotesA,
    int? VotesB,
    Guid? AiPickId,
    string? AiPickName,
    string? Verdict,
    // The vote was tied (or nobody voted), so the AI's pick decided it.
    bool? TieBreak);

public sealed record PlacementDto(int Place, Guid PlayerId, string PlayerName, bool IsYou, string? Title, string? ImageUrl);

public sealed record TournamentDto(
    IReadOnlyList<FighterDto> Fighters,
    IReadOnlyList<BracketRoundDto> Bracket,
    BracketMatchDto? ThirdPlace,
    FightDto? Fight,
    // Reveal only, best first.
    IReadOnlyList<PlacementDto>? Placements);

public sealed record MedalEntryDto(int Rank, string Name, bool IsYou, int Golds, int Silvers, int Bronzes);

public sealed record ChampionDto(int Round, string Theme, string Name);

public static class PrompterTournamentMapper
{
    public static TournamentDto Map(Room room, PrompterRound round, Player me, bool revealed)
    {
        var fighters = round.Entries
            .Where(e => e.Locked)
            .Select(e => Fighter(room, round, e.PlayerId, me)!)
            .ToList();

        var rounds = PrompterBracket.Rounds(Math.Max(round.Seeds.Count, 1));
        var current = PrompterBracket.Current(round);

        var bracket = new List<BracketRoundDto>();
        for (var r = 1; r <= rounds && round.Seeds.Count > 1; r++)
        {
            var matches = new List<BracketMatchDto>();
            for (var slot = 0; slot < round.Seeds.Count >> r; slot++)
            {
                var (a, b) = PrompterBracket.FightersOf(round, r, slot);
                var winner = PrompterBracket.WinnerOf(round, r, slot);
                var match = PrompterBracket.Find(round, r, slot, MatchKind.Bracket);
                matches.Add(new BracketMatchDto(
                    Side(room, a),
                    Side(room, b),
                    winner.Known ? winner.Player : null,
                    winner.Known,
                    IsCurrent: match is not null && match == current,
                    Walkover: winner.Known && (a.Player is null || b.Player is null || match?.Story is null)));
            }

            bracket.Add(new BracketRoundDto(PrompterBracket.RoundName(r, rounds), matches));
        }

        var third = PrompterBracket.Find(round, rounds, 0, MatchKind.ThirdPlace);
        var thirdDto = third is null
            ? null
            : new BracketMatchDto(
                Side(room, BracketSlot.Of(third.FighterA)),
                Side(room, BracketSlot.Of(third.FighterB)),
                third.Decided ? third.WinnerId : null,
                third.Decided,
                IsCurrent: third == current,
                Walkover: false);

        return new TournamentDto(
            fighters,
            bracket,
            thirdDto,
            current is null ? null : MapFight(room, round, current, me, rounds),
            revealed ? Placements(room, round, me) : null);
    }

    /// <summary>
    /// The fight on screen. Everything that would tip the vote — the AI's pick, its verdict, the
    /// running tally — stays back until the fight is decided.
    /// </summary>
    private static FightDto MapFight(Room room, PrompterRound round, PrompterMatch fight, Player me, int rounds)
    {
        var voters = room.Players.Count(p => !fight.Involves(p.Id));
        var tieBreak = fight.Decided && fight.VotesFor(fight.FighterA) == fight.VotesFor(fight.FighterB);

        return new FightDto(
            fight.Id,
            PrompterBracket.RoundName(fight.BracketRound, rounds, fight.Kind),
            Fighter(room, round, fight.FighterA, me),
            Fighter(room, round, fight.FighterB, me),
            fight.Status.ToString(),
            fight.Title,
            fight.Story,
            fight.ImageId is { } id ? $"{PrompterStateMapper.ImageRoute}/{id}" : null,
            fight.Failure,
            YouAreFighting: fight.Involves(me.Id),
            CanVote: PrompterGameService.OwesFightVote(fight, me.Id),
            YourPick: fight.VoteBy(me.Id)?.PickId,
            VotesIn: fight.Votes.Count,
            VotesExpected: voters,
            fight.Decided,
            WinnerId: fight.Decided ? fight.WinnerId : null,
            WinnerName: fight.Decided ? NameOf(room, fight.WinnerId) : null,
            VotesA: fight.Decided ? fight.VotesFor(fight.FighterA) : null,
            VotesB: fight.Decided ? fight.VotesFor(fight.FighterB) : null,
            AiPickId: fight.Decided ? fight.AiPick : null,
            AiPickName: fight.Decided && fight.AiPick is not null ? NameOf(room, fight.AiPick) : null,
            Verdict: fight.Decided ? fight.Verdict : null,
            TieBreak: fight.Decided ? tieBreak : null);
    }

    private static IReadOnlyList<PlacementDto> Placements(Room room, PrompterRound round, Player me) =>
        round.Placements
            .Select(kv =>
            {
                var entry = round.EntryBy(kv.Key);
                return new PlacementDto(
                    kv.Value,
                    kv.Key,
                    NameOf(room, kv.Key),
                    kv.Key == me.Id,
                    entry?.Title,
                    entry?.ImageId is { } id ? $"{PrompterStateMapper.ImageRoute}/{id}" : null);
            })
            .OrderBy(p => p.Place)
            .ThenBy(p => p.PlayerName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>Olympic-style: most golds, then silvers, then bronzes.</summary>
    public static IReadOnlyList<MedalEntryDto> MedalTable(Room room, PrompterState state, Player me)
    {
        var rows = room.Players
            .Select(p => new
            {
                Player = p,
                Golds = state.Placements.Count(x => x.PlayerId == p.Id && x.Place == 1),
                Silvers = state.Placements.Count(x => x.PlayerId == p.Id && x.Place == 2),
                Bronzes = state.Placements.Count(x => x.PlayerId == p.Id && x.Place == 3),
            })
            .OrderByDescending(x => x.Golds)
            .ThenByDescending(x => x.Silvers)
            .ThenByDescending(x => x.Bronzes)
            .ThenBy(x => x.Player.Seat)
            .ToList();

        var result = new List<MedalEntryDto>();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var tiedWithPrevious = i > 0
                && rows[i - 1].Golds == row.Golds
                && rows[i - 1].Silvers == row.Silvers
                && rows[i - 1].Bronzes == row.Bronzes;
            var rank = tiedWithPrevious ? result[i - 1].Rank : i + 1;
            result.Add(new MedalEntryDto(rank, row.Player.Name, row.Player.Id == me.Id, row.Golds, row.Silvers, row.Bronzes));
        }

        return result;
    }

    public static IReadOnlyList<ChampionDto> Champions(Room room, PrompterState state) =>
        state.Placements
            .Where(p => p.Place == 1)
            .OrderBy(p => p.RoundNumber)
            .Select(p => new ChampionDto(p.RoundNumber, p.Theme, NameOf(room, p.PlayerId)))
            .ToList();

    private static FighterDto? Fighter(Room room, PrompterRound round, Guid? playerId, Player me)
    {
        if (playerId is not { } id)
        {
            return null;
        }

        var entry = round.EntryBy(id);
        return new FighterDto(
            id,
            NameOf(room, id),
            id == me.Id,
            entry?.Title ?? "",
            entry?.ImageId is { } image ? $"{PrompterStateMapper.ImageRoute}/{image}" : null);
    }

    private static BracketSideDto Side(Room room, BracketSlot slot) =>
        new(slot.Known, slot.Player, slot.Player is { } id ? NameOf(room, id) : null);

    private static string NameOf(Room room, Guid? playerId) => room.ById(playerId)?.Name ?? "Someone who left";
}
