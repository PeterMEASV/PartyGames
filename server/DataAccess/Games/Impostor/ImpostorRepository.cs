using Dapper;
using DataAccess.Models;
using Npgsql;

namespace DataAccess.Games.Impostor;

/// <summary>
/// Every statement The Impostor runs. Its own tables only — rooms and players belong to the
/// shared layer.
/// </summary>
public sealed class ImpostorRepository
{
    // --- settings -----------------------------------------------------

    public async Task<HashSet<string>> LoadPacksAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode)
    {
        var joined = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "select array_to_string(enabled_packs, ',') from impostor_settings where room_code = @roomCode",
            new { roomCode },
            transaction));

        return joined is null
            ? new HashSet<string>(ImpostorPacks.DefaultIds, StringComparer.Ordinal)
            : new HashSet<string>(Split(joined), StringComparer.Ordinal);
    }

    public Task SavePacksAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode,
        IEnumerable<string> packs) =>
        connection.ExecuteAsync(new CommandDefinition(
            """
            insert into impostor_settings (room_code, enabled_packs) values (@roomCode, @packs)
            on conflict (room_code) do update set enabled_packs = excluded.enabled_packs
            """,
            new { roomCode, packs = packs.ToArray() },
            transaction));

    // --- rounds -------------------------------------------------------

    public async Task<ImpostorRound?> LoadRoundAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode,
        int number)
    {
        var row = await connection.QuerySingleOrDefaultAsync<RoundRow>(new CommandDefinition(
            """
            select id            as Id,
                   round_number  as Number,
                   prompt_text   as PromptText,
                   prompt_pack   as PromptPack,
                   answer_format as Format,
                   emoji_count   as EmojiCount,
                   answer_hint   as AnswerHint,
                   impostor_id   as ImpostorId,
                   stage         as Stage,
                   voided        as Voided
            from impostor_rounds
            where room_code = @roomCode and round_number = @number
            """,
            new { roomCode, number },
            transaction));

        if (row is null)
        {
            return null;
        }

        var answers = await connection.QueryAsync<AnswerRow>(new CommandDefinition(
            """
            select id as Id, player_id as PlayerId, answer as Text
            from impostor_answers
            where round_id = @roundId
            order by submitted_at
            """,
            new { roundId = row.Id },
            transaction));

        var votes = await connection.QueryAsync<VoteRow>(new CommandDefinition(
            """
            select id as Id, voter_id as VoterId, suspect_id as SuspectId
            from impostor_votes
            where round_id = @roundId
            order by submitted_at
            """,
            new { roundId = row.Id },
            transaction));

        return new ImpostorRound
        {
            Id = row.Id,
            Number = row.Number,
            PromptText = row.PromptText,
            PromptPack = row.PromptPack,
            Format = Enum.Parse<AnswerFormat>(row.Format),
            EmojiCount = row.EmojiCount,
            // Rounds from before per-prompt subjects fall back to the bare format hint.
            AnswerHint = string.IsNullOrEmpty(row.AnswerHint)
                ? ImpostorPrompts.Hint(Enum.Parse<AnswerFormat>(row.Format), row.EmojiCount)
                : row.AnswerHint,
            ImpostorId = row.ImpostorId,
            Stage = Enum.Parse<ImpostorStage>(row.Stage),
            Voided = row.Voided,
            Answers = answers
                .Select(a => new ImpostorAnswer { Id = a.Id, PlayerId = a.PlayerId, Text = a.Text })
                .ToList(),
            Votes = votes
                .Select(v => new ImpostorVote { Id = v.Id, VoterId = v.VoterId, SuspectId = v.SuspectId })
                .ToList(),
        };
    }

    /// <summary>Prompts this room has already used, so the next round can avoid them.</summary>
    public async Task<IReadOnlySet<string>> UsedPromptsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode)
    {
        var texts = await connection.QueryAsync<string>(new CommandDefinition(
            "select prompt_text from impostor_rounds where room_code = @roomCode",
            new { roomCode },
            transaction));

        return texts.ToHashSet(StringComparer.Ordinal);
    }

    public Task<long> InsertRoundAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode,
        int number,
        Prompt prompt,
        Guid impostorId) =>
        connection.ExecuteScalarAsync<long>(new CommandDefinition(
            """
            insert into impostor_rounds (room_code, round_number, prompt_text, prompt_pack,
                                         answer_format, emoji_count, answer_hint, impostor_id, stage)
            values (@roomCode, @number, @text, @pack, @format, @emojiCount, @hint, @impostorId, @stage)
            returning id
            """,
            new
            {
                roomCode,
                number,
                text = prompt.Text,
                pack = prompt.Pack,
                format = prompt.Format.ToString(),
                emojiCount = prompt.EmojiCount,
                hint = ImpostorPrompts.HintFor(prompt),
                impostorId,
                stage = nameof(ImpostorStage.Answering),
            },
            transaction));

    public Task SaveRoundAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, ImpostorRound round) =>
        connection.ExecuteAsync(new CommandDefinition(
            """
            update impostor_rounds
            set stage        = @stage,
                voided       = @Voided,
                completed_at = case when @completed then coalesce(completed_at, now()) else completed_at end
            where id = @Id
            """,
            new { stage = round.Stage.ToString(), round.Voided, completed = round.Voided, round.Id },
            transaction));

    public Task CompleteRoundAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, long roundId) =>
        connection.ExecuteAsync(new CommandDefinition(
            "update impostor_rounds set completed_at = now() where id = @roundId",
            new { roundId },
            transaction));

    public Task DeleteRoundsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string roomCode) =>
        connection.ExecuteAsync(new CommandDefinition(
            "delete from impostor_rounds where room_code = @roomCode",
            new { roomCode },
            transaction));

    // --- answers and votes --------------------------------------------

    public Task<long> InsertAnswerAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long roundId,
        Guid playerId,
        string? answer) =>
        connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "insert into impostor_answers (round_id, player_id, answer) values (@roundId, @playerId, @answer) returning id",
            new { roundId, playerId, answer },
            transaction));

    public Task<long> InsertVoteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long roundId,
        Guid voterId,
        Guid? suspectId) =>
        connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "insert into impostor_votes (round_id, voter_id, suspect_id) values (@roundId, @voterId, @suspectId) returning id",
            new { roundId, voterId, suspectId },
            transaction));

    // --- row shapes ---------------------------------------------------

    private sealed record RoundRow(
        long Id,
        int Number,
        string PromptText,
        string PromptPack,
        string Format,
        int EmojiCount,
        string AnswerHint,
        Guid? ImpostorId,
        string Stage,
        bool Voided);

    private sealed record AnswerRow(long Id, Guid PlayerId, string? Text);

    private sealed record VoteRow(long Id, Guid VoterId, Guid? SuspectId);

    private static IEnumerable<string> Split(string? joined) =>
        string.IsNullOrEmpty(joined) ? [] : joined.Split(',', StringSplitOptions.RemoveEmptyEntries);
}
