using Dapper;
using Npgsql;

namespace DataAccess.Games.Prompter;

/// <summary>A picture as stored: its bytes and what kind of image they are.</summary>
public sealed record StoredImage(string MimeType, byte[] Data);

/// <summary>
/// Every statement Prompter runs. Its own tables only — rooms and players belong to the shared
/// layer.
/// </summary>
public sealed class PrompterRepository(Database database)
{
    // --- rounds -------------------------------------------------------

    public async Task<PrompterRound?> LoadRoundAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode,
        int number)
    {
        var row = await connection.QuerySingleOrDefaultAsync<RoundRow>(new CommandDefinition(
            """
            select id           as Id,
                   round_number as Number,
                   theme_id     as ThemeId,
                   theme_title  as ThemeTitle,
                   question_1   as Question1,
                   question_2   as Question2,
                   question_3   as Question3,
                   stage        as Stage,
                   mode         as Mode,
                   bracket_shown as BracketShown
            from prompter_rounds
            where room_code = @roomCode and round_number = @number
            """,
            new { roomCode, number },
            transaction));

        if (row is null)
        {
            return null;
        }

        var entries = await connection.QueryAsync<EntryRow>(new CommandDefinition(
            $"""
            select {EntryColumns}
            from prompter_entries
            where round_id = @roundId
            order by id
            """,
            new { roundId = row.Id },
            transaction));

        var votes = await connection.QueryAsync<VoteRow>(new CommandDefinition(
            """
            select id as Id, voter_id as VoterId, target_id as TargetId
            from prompter_votes
            where round_id = @roundId
            order by submitted_at
            """,
            new { roundId = row.Id },
            transaction));

        var round = new PrompterRound
        {
            Id = row.Id,
            Number = row.Number,
            ThemeId = row.ThemeId,
            ThemeTitle = row.ThemeTitle,
            Questions = [row.Question1, row.Question2, row.Question3],
            Mode = Enum.Parse<PrompterMode>(row.Mode),
            Stage = Enum.Parse<PrompterStage>(row.Stage),
            BracketShown = row.BracketShown,
            Entries = entries.Select(ToEntry).ToList(),
            Votes = votes
                .Select(v => new PrompterVote { Id = v.Id, VoterId = v.VoterId, TargetId = v.TargetId })
                .ToList(),
        };

        if (round.Mode == PrompterMode.Tournament)
        {
            await LoadBracketAsync(connection, transaction, round);
        }

        return round;
    }

    private async Task LoadBracketAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, PrompterRound round)
    {
        var seeds = await connection.QueryAsync<SeedRow>(new CommandDefinition(
            "select slot as Slot, player_id as PlayerId from prompter_seeds where round_id = @roundId order by slot",
            new { roundId = round.Id },
            transaction));
        round.Seeds.AddRange(seeds.Select(s => s.PlayerId));

        var matches = (await connection.QueryAsync<MatchRow>(new CommandDefinition(
            $"select {MatchColumns} from prompter_matches where round_id = @roundId order by id",
            new { roundId = round.Id },
            transaction))).ToList();

        var votes = (await connection.QueryAsync<MatchVoteRow>(new CommandDefinition(
            """
            select v.id as Id, v.match_id as MatchId, v.voter_id as VoterId, v.pick_id as PickId
            from prompter_match_votes v
            join prompter_matches m on m.id = v.match_id
            where m.round_id = @roundId
            order by v.id
            """,
            new { roundId = round.Id },
            transaction))).ToLookup(v => v.MatchId);

        round.Matches.AddRange(matches.Select(m => ToMatch(m, votes[m.Id])));

        var placements = await connection.QueryAsync<(Guid PlayerId, int Place)>(new CommandDefinition(
            "select player_id, place from prompter_placements where round_id = @roundId",
            new { roundId = round.Id },
            transaction));
        foreach (var (playerId, place) in placements)
        {
            round.Placements[playerId] = place;
        }
    }

    // --- settings -----------------------------------------------------

    public async Task<PrompterMode> LoadModeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string roomCode)
    {
        var mode = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "select mode from prompter_settings where room_code = @roomCode",
            new { roomCode },
            transaction));

        return mode is null ? PrompterMode.Ffa : Enum.Parse<PrompterMode>(mode);
    }

    public Task SaveModeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string roomCode, PrompterMode mode) =>
        connection.ExecuteAsync(new CommandDefinition(
            """
            insert into prompter_settings (room_code, mode) values (@roomCode, @mode)
            on conflict (room_code) do update set mode = excluded.mode
            """,
            new { roomCode, mode = mode.ToString() },
            transaction));

    /// <summary>Themes this room has already played, so the next round can avoid them.</summary>
    public async Task<IReadOnlySet<string>> UsedThemesAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode)
    {
        var ids = await connection.QueryAsync<string>(new CommandDefinition(
            "select theme_id from prompter_rounds where room_code = @roomCode",
            new { roomCode },
            transaction));

        return ids.ToHashSet(StringComparer.Ordinal);
    }

    public Task<long> InsertRoundAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode,
        int number,
        PrompterTheme theme,
        PrompterMode mode) =>
        connection.ExecuteScalarAsync<long>(new CommandDefinition(
            """
            insert into prompter_rounds (room_code, round_number, theme_id, theme_title,
                                         question_1, question_2, question_3, stage, mode)
            values (@roomCode, @number, @id, @title, @q1, @q2, @q3, @stage, @mode)
            returning id
            """,
            new
            {
                roomCode,
                number,
                mode = mode.ToString(),
                id = theme.Id,
                title = theme.Title,
                q1 = theme.Question1,
                q2 = theme.Question2,
                q3 = theme.Question3,
                stage = nameof(PrompterStage.Creating),
            },
            transaction));

    public Task SaveBracketShownAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, PrompterRound round) =>
        connection.ExecuteAsync(new CommandDefinition(
            "update prompter_rounds set bracket_shown = @BracketShown where id = @Id",
            new { round.BracketShown, round.Id },
            transaction));

    public Task SaveStageAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, PrompterRound round) =>
        connection.ExecuteAsync(new CommandDefinition(
            "update prompter_rounds set stage = @stage where id = @Id",
            new { stage = round.Stage.ToString(), round.Id },
            transaction));

    public Task CompleteRoundAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long roundId,
        Guid? winnerId,
        string? winnerName = null) =>
        connection.ExecuteAsync(new CommandDefinition(
            """
            update prompter_rounds
            set completed_at = now(), winner_id = @winnerId, winner_name = @winnerName
            where id = @roundId
            """,
            new { roundId, winnerId, winnerName },
            transaction));

    public Task DeleteRoundsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string roomCode) =>
        connection.ExecuteAsync(new CommandDefinition(
            "delete from prompter_rounds where room_code = @roomCode",
            new { roomCode },
            transaction));

    // --- entries ------------------------------------------------------

    public Task<long> InsertEntryAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long roundId,
        PrompterEntry entry) =>
        connection.ExecuteScalarAsync<long>(new CommandDefinition(
            """
            insert into prompter_entries (round_id, player_id, player_name, answer_1, answer_2, answer_3,
                                          status, pending_kind, generation, generation_started_at)
            values (@roundId, @PlayerId, @PlayerName, @Answer1, @Answer2, @Answer3,
                    @status, @kind, @Generation, @GenerationStartedAt)
            returning id
            """,
            new
            {
                roundId,
                entry.PlayerId,
                entry.PlayerName,
                entry.Answer1,
                entry.Answer2,
                entry.Answer3,
                status = entry.Status.ToString(),
                kind = entry.PendingKind.ToString(),
                entry.Generation,
                entry.GenerationStartedAt,
            },
            transaction));

    /// <summary>Writes every mutable column of an entry back. Entries are small; one statement keeps it simple.</summary>
    public Task SaveEntryAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, PrompterEntry entry) =>
        connection.ExecuteAsync(new CommandDefinition(
            """
            update prompter_entries
            set answer_1              = @Answer1,
                answer_2              = @Answer2,
                answer_3              = @Answer3,
                status                = @status,
                pending_kind          = @kind,
                generation            = @Generation,
                generation_started_at = @GenerationStartedAt,
                rerolled              = @Rerolled,
                locked                = @Locked,
                title                 = @Title,
                description           = @Description,
                image_prompt          = @ImagePrompt,
                image_id              = @ImageId,
                previous_idea         = @PreviousIdea,
                failure               = @Failure,
                present_order         = @PresentOrder,
                shown                 = @Shown,
                presented             = @Presented
            where id = @Id
            """,
            new
            {
                entry.Answer1,
                entry.Answer2,
                entry.Answer3,
                status = entry.Status.ToString(),
                kind = entry.PendingKind.ToString(),
                entry.Generation,
                entry.GenerationStartedAt,
                entry.Rerolled,
                entry.Locked,
                entry.Title,
                entry.Description,
                entry.ImagePrompt,
                entry.ImageId,
                entry.PreviousIdea,
                entry.Failure,
                entry.PresentOrder,
                entry.Shown,
                entry.Presented,
                entry.Id,
            },
            transaction));

    // --- images -------------------------------------------------------

    public Task InsertImageAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid id,
        long entryId,
        string mimeType,
        byte[] data) =>
        connection.ExecuteAsync(new CommandDefinition(
            "insert into prompter_images (id, entry_id, mime_type, data) values (@id, @entryId, @mimeType, @data)",
            new { id, entryId, mimeType, data },
            transaction));

    public Task InsertMatchImageAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid id,
        long matchId,
        string mimeType,
        byte[] data) =>
        connection.ExecuteAsync(new CommandDefinition(
            """
            delete from prompter_images where match_id = @matchId;
            insert into prompter_images (id, match_id, mime_type, data) values (@id, @matchId, @mimeType, @data);
            """,
            new { id, matchId, mimeType, data },
            transaction));

    /// <summary>Drops an entry's pictures other than the one it now shows — a reroll replaces the first.</summary>
    public Task DeleteOtherImagesAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long entryId,
        Guid keep) =>
        connection.ExecuteAsync(new CommandDefinition(
            "delete from prompter_images where entry_id = @entryId and id <> @keep",
            new { entryId, keep },
            transaction));

    /// <summary>For the image endpoint. Reads outside any room lock: an image never changes once written.</summary>
    public async Task<StoredImage?> LoadImageAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<StoredImage>(new CommandDefinition(
            "select mime_type as MimeType, data as Data from prompter_images where id = @id",
            new { id },
            cancellationToken: cancellationToken));
    }

    // --- votes --------------------------------------------------------

    public Task<long> InsertVoteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long roundId,
        Guid voterId,
        Guid? targetId) =>
        connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "insert into prompter_votes (round_id, voter_id, target_id) values (@roundId, @voterId, @targetId) returning id",
            new { roundId, voterId, targetId },
            transaction));

    // --- tournament ---------------------------------------------------

    public async Task InsertSeedsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long roundId,
        IReadOnlyList<Guid?> seeds)
    {
        for (var slot = 0; slot < seeds.Count; slot++)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "insert into prompter_seeds (round_id, slot, player_id) values (@roundId, @slot, @playerId)",
                new { roundId, slot, playerId = seeds[slot] },
                transaction));
        }
    }

    public Task<long> InsertMatchAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long roundId,
        PrompterMatch match) =>
        connection.ExecuteScalarAsync<long>(new CommandDefinition(
            """
            insert into prompter_matches (round_id, bracket_round, slot, kind, fighter_a, fighter_b,
                                          status, generation, generation_started_at)
            values (@roundId, @BracketRound, @Slot, @kind, @FighterA, @FighterB,
                    @status, @Generation, @GenerationStartedAt)
            returning id
            """,
            new
            {
                roundId,
                match.BracketRound,
                match.Slot,
                kind = match.Kind.ToString(),
                match.FighterA,
                match.FighterB,
                status = match.Status.ToString(),
                match.Generation,
                match.GenerationStartedAt,
            },
            transaction));

    public Task SaveMatchAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, PrompterMatch match) =>
        connection.ExecuteAsync(new CommandDefinition(
            """
            update prompter_matches
            set status                = @status,
                generation            = @Generation,
                generation_started_at = @GenerationStartedAt,
                title                 = @Title,
                story                 = @Story,
                image_prompt          = @ImagePrompt,
                image_id              = @ImageId,
                -- Blank only when that player has since left: keep them on the record.
                ai_pick               = coalesce(@AiPick, ai_pick),
                verdict               = @Verdict,
                failure               = @Failure,
                decided               = @Decided,
                winner_id             = coalesce(@WinnerId, winner_id),
                closed                = @Closed
            where id = @Id
            """,
            new
            {
                status = match.Status.ToString(),
                match.Generation,
                match.GenerationStartedAt,
                match.Title,
                match.Story,
                match.ImagePrompt,
                match.ImageId,
                match.AiPick,
                match.Verdict,
                match.Failure,
                match.Decided,
                match.WinnerId,
                match.Closed,
                match.Id,
            },
            transaction));

    public Task<long> InsertMatchVoteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long matchId,
        Guid voterId,
        Guid? pickId) =>
        connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "insert into prompter_match_votes (match_id, voter_id, pick_id) values (@matchId, @voterId, @pickId) returning id",
            new { matchId, voterId, pickId },
            transaction));

    public async Task SavePlacementsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long roundId,
        IReadOnlyDictionary<Guid, int> placements)
    {
        foreach (var (playerId, place) in placements)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                insert into prompter_placements (round_id, player_id, place) values (@roundId, @playerId, @place)
                on conflict (round_id, player_id) do update set place = excluded.place
                """,
                new { roundId, playerId, place },
                transaction));
        }
    }

    /// <summary>Every finished tournament's placements in this room, for the medal table.</summary>
    public Task<IEnumerable<PrompterPlacement>> LoadAllPlacementsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode) =>
        connection.QueryAsync<PrompterPlacement>(new CommandDefinition(
            """
            select r.round_number as RoundNumber, r.theme_title as Theme, p.player_id as PlayerId, p.place as Place
            from prompter_placements p
            join prompter_rounds r on r.id = p.round_id
            where r.room_code = @roomCode
            order by r.round_number, p.place
            """,
            new { roomCode },
            transaction));

    public Task<IEnumerable<PrompterChampion>> LoadChampionsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode) =>
        connection.QueryAsync<PrompterChampion>(new CommandDefinition(
            """
            select round_number as RoundNumber, theme_title as Theme, winner_name as Name
            from prompter_rounds
            where room_code = @roomCode and mode = 'Tournament'
              and completed_at is not null and winner_name is not null
            order by round_number
            """,
            new { roomCode },
            transaction));

    // --- leaderboard --------------------------------------------------

    public Task<IEnumerable<PrompterTally>> LoadTalliesAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode) =>
        connection.QueryAsync<PrompterTally>(new CommandDefinition(
            """
            select p.id as PlayerId,
                   (select count(*)::int from prompter_votes v
                      join prompter_rounds r on r.id = v.round_id
                     where r.room_code = @roomCode and v.target_id = p.id) as VotesReceived,
                   (select count(*)::int from prompter_rounds r
                     where r.room_code = @roomCode and r.winner_id = p.id) as RoundsWon
            from players p
            where p.room_code = @roomCode
            """,
            new { roomCode },
            transaction));

    // --- row shapes ---------------------------------------------------

    private const string EntryColumns =
        """
        id                    as Id,
        player_id             as PlayerId,
        player_name           as PlayerName,
        answer_1              as Answer1,
        answer_2              as Answer2,
        answer_3              as Answer3,
        status                as Status,
        pending_kind          as PendingKind,
        generation            as Generation,
        generation_started_at as GenerationStartedAt,
        rerolled              as Rerolled,
        locked                as Locked,
        title                 as Title,
        description           as Description,
        image_prompt          as ImagePrompt,
        image_id              as ImageId,
        previous_idea         as PreviousIdea,
        failure               as Failure,
        present_order         as PresentOrder,
        shown                 as Shown,
        presented             as Presented
        """;

    private static PrompterEntry ToEntry(EntryRow row) => new()
    {
        Id = row.Id,
        PlayerId = row.PlayerId,
        PlayerName = row.PlayerName,
        Answer1 = row.Answer1,
        Answer2 = row.Answer2,
        Answer3 = row.Answer3,
        Status = Enum.Parse<EntryStatus>(row.Status),
        PendingKind = Enum.Parse<GenerationKind>(row.PendingKind),
        Generation = row.Generation,
        GenerationStartedAt = row.GenerationStartedAt,
        Rerolled = row.Rerolled,
        Locked = row.Locked,
        Title = row.Title,
        Description = row.Description,
        ImagePrompt = row.ImagePrompt,
        ImageId = row.ImageId,
        PreviousIdea = row.PreviousIdea,
        Failure = row.Failure,
        PresentOrder = row.PresentOrder,
        Shown = row.Shown,
        Presented = row.Presented,
    };

    private sealed record RoundRow(
        long Id,
        int Number,
        string ThemeId,
        string ThemeTitle,
        string Question1,
        string Question2,
        string Question3,
        string Stage,
        string Mode,
        int BracketShown);

    private sealed record SeedRow(int Slot, Guid? PlayerId);

    private sealed record MatchVoteRow(long Id, long MatchId, Guid VoterId, Guid? PickId);

    private const string MatchColumns =
        """
        id                    as Id,
        bracket_round         as BracketRound,
        slot                  as Slot,
        kind                  as Kind,
        fighter_a             as FighterA,
        fighter_b             as FighterB,
        status                as Status,
        generation            as Generation,
        generation_started_at as GenerationStartedAt,
        title                 as Title,
        story                 as Story,
        image_prompt          as ImagePrompt,
        image_id              as ImageId,
        ai_pick               as AiPick,
        verdict               as Verdict,
        failure               as Failure,
        decided               as Decided,
        winner_id             as WinnerId,
        closed                as Closed
        """;

    private sealed class MatchRow
    {
        public long Id { get; init; }
        public int BracketRound { get; init; }
        public int Slot { get; init; }
        public string Kind { get; init; } = "";
        public Guid? FighterA { get; init; }
        public Guid? FighterB { get; init; }
        public string Status { get; init; } = "";
        public int Generation { get; init; }
        public DateTime GenerationStartedAt { get; init; }
        public string? Title { get; init; }
        public string? Story { get; init; }
        public string? ImagePrompt { get; init; }
        public Guid? ImageId { get; init; }
        public Guid? AiPick { get; init; }
        public string? Verdict { get; init; }
        public string? Failure { get; init; }
        public bool Decided { get; init; }
        public Guid? WinnerId { get; init; }
        public bool Closed { get; init; }
    }

    private static PrompterMatch ToMatch(MatchRow row, IEnumerable<MatchVoteRow> votes) => new()
    {
        Id = row.Id,
        BracketRound = row.BracketRound,
        Slot = row.Slot,
        Kind = Enum.Parse<MatchKind>(row.Kind),
        FighterA = row.FighterA,
        FighterB = row.FighterB,
        Status = Enum.Parse<EntryStatus>(row.Status),
        Generation = row.Generation,
        GenerationStartedAt = row.GenerationStartedAt,
        Title = row.Title,
        Story = row.Story,
        ImagePrompt = row.ImagePrompt,
        ImageId = row.ImageId,
        AiPick = row.AiPick,
        Verdict = row.Verdict,
        Failure = row.Failure,
        Decided = row.Decided,
        WinnerId = row.WinnerId,
        Closed = row.Closed,
        Votes = votes.Select(v => new PrompterMatchVote { Id = v.Id, VoterId = v.VoterId, PickId = v.PickId }).ToList(),
    };

    // A class with settable properties rather than a positional record: Dapper maps the
    // timestamptz to DateTime, which it cannot hand to a DateTimeOffset constructor parameter.
    private sealed class EntryRow
    {
        public long Id { get; init; }
        public Guid PlayerId { get; init; }
        public string? PlayerName { get; init; }
        public string Answer1 { get; init; } = "";
        public string Answer2 { get; init; } = "";
        public string Answer3 { get; init; } = "";
        public string Status { get; init; } = "";
        public string PendingKind { get; init; } = "";
        public int Generation { get; init; }
        public DateTime GenerationStartedAt { get; init; }
        public bool Rerolled { get; init; }
        public bool Locked { get; init; }
        public string? Title { get; init; }
        public string? Description { get; init; }
        public string? ImagePrompt { get; init; }
        public Guid? ImageId { get; init; }
        public string? PreviousIdea { get; init; }
        public string? Failure { get; init; }
        public int? PresentOrder { get; init; }
        public bool Shown { get; init; }
        public bool Presented { get; init; }
    }

    private sealed record VoteRow(long Id, Guid VoterId, Guid? TargetId);
}
