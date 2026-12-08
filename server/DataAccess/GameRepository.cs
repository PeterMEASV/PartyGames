using Dapper;
using DataAccess.Models;
using DataAccess.Rooms;
using Npgsql;

namespace DataAccess;

/// <summary>
/// Every statement the game runs. Callers pass in their own connection and transaction so a whole
/// hub action commits or rolls back as one unit.
/// </summary>
public sealed class GameRepository
{
    /// <summary>Postgres unique_violation, used to retry a room code collision.</summary>
    public const string UniqueViolation = "23505";

    // --- lookups ------------------------------------------------------

    /// <summary>
    /// Takes a row lock on the room for the rest of the transaction. Players acting at the
    /// same instant queue up here instead of racing.
    /// </summary>
    public async Task<bool> LockRoomAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string code)
    {
        var found = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "select code from rooms where code = @code for update",
            new { code },
            transaction));

        return found is not null;
    }

    public Task<string?> FindRoomCodeByConnectionAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string connectionId) =>
        connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "select room_code from players where connection_id = @connectionId",
            new { connectionId },
            transaction));

    public Task<string?> FindRoomCodeByTokenAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string token) =>
        connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "select room_code from players where token = @token",
            new { token },
            transaction));

    /// <summary>A code's game and joinability, for routing from the landing page. No lock, no join.</summary>
    public Task<RoomSummary?> LookupRoomAsync(NpgsqlConnection connection, string code) =>
        connection.QuerySingleOrDefaultAsync<RoomSummary?>(new CommandDefinition(
            """
            select r.code                              as Code,
                   r.game                              as Game,
                   r.phase                             as Phase,
                   (select count(*)::int from players p where p.room_code = r.code) as Players,
                   @maxPlayers                         as MaxPlayers
            from rooms r
            where r.code = @code
            """,
            new { code, maxPlayers = Room.MaxPlayers }));

    /// <summary>
    /// The shared core of a room: the row itself and its players. A game's own state is loaded on
    /// top by its rules (<c>IGameRules.LoadStateAsync</c>), so a room for one game never pays to
    /// load another's.
    /// </summary>
    public async Task<Room?> LoadRoomAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string code)
    {
        var roomRow = await connection.QuerySingleOrDefaultAsync<RoomRow>(new CommandDefinition(
            """
            select code               as Code,
                   game               as Game,
                   phase              as Phase,
                   mode               as Mode,
                   total_rounds       as TotalRounds,
                   array_to_string(enabled_packs, ',') as EnabledPacks,
                   current_round      as CurrentRound,
                   host_player_id     as HostId,
                   last_clue_giver_id as LastClueGiverId
            from rooms
            where code = @code
            """,
            new { code },
            transaction));

        if (roomRow is null)
        {
            return null;
        }

        var playerRows = await connection.QueryAsync<PlayerRow>(new CommandDefinition(
            """
            select id            as Id,
                   name          as Name,
                   token         as Token,
                   seat::int     as Seat,
                   connection_id as ConnectionId,
                   score         as Score,
                   team_id       as TeamId
            from players
            where room_code = @code
            order by seat
            """,
            new { code },
            transaction));

        var room = new Room
        {
            Code = roomRow.Code,
            Game = roomRow.Game,
            Phase = Enum.Parse<RoomPhase>(roomRow.Phase),
            Mode = Enum.Parse<GameMode>(roomRow.Mode),
            TotalRounds = roomRow.TotalRounds,
            EnabledPacks = new HashSet<string>(SplitList(roomRow.EnabledPacks), StringComparer.Ordinal),
            CurrentRound = roomRow.CurrentRound,
            HostId = roomRow.HostId,
            LastClueGiverId = roomRow.LastClueGiverId,
            Players = playerRows.Select(p => new Player
            {
                Id = p.Id,
                Name = p.Name,
                Token = p.Token,
                Seat = p.Seat,
                ConnectionId = p.ConnectionId,
                Score = p.Score,
                TeamId = p.TeamId,
            }).ToList(),
        };

        return room;
    }

    /// <summary>Quick Procent's own state: its teams, the live round, and the end-of-game best guesses.</summary>
    public async Task LoadProcentStateAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room)
    {
        var teamRows = await connection.QueryAsync<TeamRow>(new CommandDefinition(
            """
            select id                 as Id,
                   ordinal            as Ordinal,
                   score              as Score,
                   last_clue_giver_id as LastClueGiverId
            from teams
            where room_code = @code
            order by ordinal
            """,
            new { code = room.Code },
            transaction));

        room.Teams.AddRange(teamRows.Select(t => new Team
        {
            Id = t.Id,
            Ordinal = t.Ordinal,
            Score = t.Score,
            LastClueGiverId = t.LastClueGiverId,
        }));

        if (room.CurrentRound > 0)
        {
            room.Round = await LoadRoundAsync(connection, transaction, room.Code, room.CurrentRound);
        }

        if (room.Phase == RoomPhase.Finished)
        {
            room.BestGuesses.AddRange(await LoadBestGuessesAsync(connection, transaction, room.Code));
        }
    }

    private static async Task<Round?> LoadRoundAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string code,
        int number)
    {
        var roundRow = await connection.QuerySingleOrDefaultAsync<RoundRow>(new CommandDefinition(
            """
            select id               as Id,
                   round_number     as Number,
                   theme_question   as ThemeQuestion,
                   theme_low_label  as ThemeLowLabel,
                   theme_high_label as ThemeHighLabel,
                   theme_pack       as ThemePack,
                   value::int       as Value,
                   array_to_string(boosted_ids, ',') as BoostedIds
            from rounds
            where room_code = @code and round_number = @number
            """,
            new { code, number },
            transaction));

        if (roundRow is null)
        {
            return null;
        }

        var clueRows = await connection.QueryAsync<ClueRow>(new CommandDefinition(
            """
            select id            as Id,
                   team_id       as TeamId,
                   clue_giver_id as ClueGiverId,
                   clue          as Text,
                   points        as Points,
                   voided        as Voided
            from clues
            where round_id = @roundId
            order by id
            """,
            new { roundId = roundRow.Id },
            transaction));

        var guessRows = await connection.QueryAsync<GuessRow>(new CommandDefinition(
            """
            select id         as Id,
                   player_id  as PlayerId,
                   guess::int as Value,
                   points     as Points
            from guesses
            where round_id = @roundId
            order by submitted_at
            """,
            new { roundId = roundRow.Id },
            transaction));

        return new Round
        {
            Id = roundRow.Id,
            Number = roundRow.Number,
            Theme = new Theme(roundRow.ThemeQuestion, roundRow.ThemeLowLabel, roundRow.ThemeHighLabel, roundRow.ThemePack),
            Value = roundRow.Value,
            BoostedIds = SplitList(roundRow.BoostedIds).Select(Guid.Parse).ToHashSet(),
            Clues = clueRows.Select(c => new Clue
            {
                Id = c.Id,
                TeamId = c.TeamId,
                ClueGiverId = c.ClueGiverId,
                Text = c.Text,
                Points = c.Points,
                Voided = c.Voided,
            }).ToList(),
            Guesses = guessRows.Select(g => new Guess
            {
                Id = g.Id,
                PlayerId = g.PlayerId,
                Value = g.Value,
                Points = g.Points,
            }).ToList(),
        };
    }

    /// <summary>Each player's highest-scoring real guess, with the clue they were working from.</summary>
    public static Task<IEnumerable<BestGuess>> LoadBestGuessesAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string code) =>
        connection.QueryAsync<BestGuess>(new CommandDefinition(
            """
            select distinct on (g.player_id)
                   g.player_id      as PlayerId,
                   r.round_number   as RoundNumber,
                   r.theme_question as ThemeQuestion,
                   c.clue           as Clue,
                   g.guess::int     as Guess,
                   r.value::int     as Actual,
                   g.points         as Points
            from guesses g
            join rounds r  on r.id = g.round_id
            join players p on p.id = g.player_id
            join clues c   on c.round_id = r.id and c.team_id is not distinct from p.team_id
            where r.room_code = @code
              and g.guess is not null
              and c.clue is not null
            order by g.player_id, g.points desc, g.submitted_at
            """,
            new { code },
            transaction));

    // --- room and player writes --------------------------------------

    public Task InsertRoomAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string code, string game) =>
        connection.ExecuteAsync(new CommandDefinition(
            "insert into rooms (code, game, phase, mode, total_rounds) values (@code, @game, @phase, @mode, @rounds)",
            new
            {
                code,
                game,
                phase = nameof(RoomPhase.Lobby),
                mode = nameof(GameMode.FreeForAll),
                rounds = Room.DefaultRounds,
            },
            transaction));

    public Task SaveRoomAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Room room) =>
        connection.ExecuteAsync(new CommandDefinition(
            """
            update rooms
            set phase              = @phase,
                mode               = @mode,
                total_rounds       = @TotalRounds,
                enabled_packs      = @EnabledPacks,
                current_round      = @CurrentRound,
                host_player_id     = @HostId,
                last_clue_giver_id = @LastClueGiverId,
                last_activity      = now()
            where code = @Code
            """,
            new
            {
                phase = room.Phase.ToString(),
                mode = room.Mode.ToString(),
                room.TotalRounds,
                EnabledPacks = room.EnabledPacks.ToArray(),
                room.CurrentRound,
                room.HostId,
                room.LastClueGiverId,
                room.Code,
            },
            transaction));

    public Task InsertPlayerAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode,
        Player player) =>
        connection.ExecuteAsync(new CommandDefinition(
            """
            insert into players (id, room_code, name, token, seat, connection_id, team_id)
            values (@Id, @roomCode, @Name, @Token, @Seat, @ConnectionId, @TeamId)
            """,
            new { player.Id, roomCode, player.Name, player.Token, player.Seat, player.ConnectionId, player.TeamId },
            transaction));

    public Task SavePlayerAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Player player) =>
        connection.ExecuteAsync(new CommandDefinition(
            "update players set score = @Score, team_id = @TeamId where id = @Id",
            new { player.Score, player.TeamId, player.Id },
            transaction));

    public Task AttachConnectionAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid playerId,
        string connectionId) =>
        connection.ExecuteAsync(new CommandDefinition(
            "update players set connection_id = @connectionId, last_seen = now() where id = @playerId",
            new { connectionId, playerId },
            transaction));

    /// <summary>
    /// Marks a player offline, but only if they are still on the connection that dropped.
    /// If they already reconnected elsewhere, the newer connection wins and this does nothing.
    /// </summary>
    public Task DetachConnectionAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string connectionId) =>
        connection.ExecuteAsync(new CommandDefinition(
            "update players set connection_id = null, last_seen = now() where connection_id = @connectionId",
            new { connectionId },
            transaction));

    public Task DeletePlayerAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid playerId) =>
        connection.ExecuteAsync(new CommandDefinition(
            "delete from players where id = @playerId",
            new { playerId },
            transaction));

    public Task DeleteRoomAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string code) =>
        connection.ExecuteAsync(new CommandDefinition(
            "delete from rooms where code = @code",
            new { code },
            transaction));

    /// <summary>Drops rooms nobody has touched in a while, along with everything in them.</summary>
    public Task<int> DeleteStaleRoomsAsync(NpgsqlConnection connection, TimeSpan olderThan) =>
        connection.ExecuteAsync(
            "delete from rooms where last_activity < now() - @olderThan",
            new { olderThan });

    // --- team writes --------------------------------------------------

    public Task InsertTeamAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string roomCode, Team team) =>
        connection.ExecuteAsync(new CommandDefinition(
            "insert into teams (id, room_code, ordinal) values (@Id, @roomCode, @Ordinal)",
            new { team.Id, roomCode, team.Ordinal },
            transaction));

    public Task SaveTeamAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Team team) =>
        connection.ExecuteAsync(new CommandDefinition(
            "update teams set score = @Score, last_clue_giver_id = @LastClueGiverId where id = @Id",
            new { team.Score, team.LastClueGiverId, team.Id },
            transaction));

    public Task DeleteTeamAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid teamId) =>
        connection.ExecuteAsync(new CommandDefinition(
            "delete from teams where id = @teamId",
            new { teamId },
            transaction));

    /// <summary>Every theme this room has already played, so the next round can avoid them.</summary>
    public async Task<IReadOnlySet<string>> UsedThemeQuestionsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode)
    {
        var questions = await connection.QueryAsync<string>(new CommandDefinition(
            "select theme_question from rounds where room_code = @roomCode",
            new { roomCode },
            transaction));

        return questions.ToHashSet(StringComparer.Ordinal);
    }

    // --- round writes -------------------------------------------------

    public Task<long> InsertRoundAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string roomCode,
        int number,
        Theme theme,
        int value,
        IEnumerable<Guid> boostedIds) =>
        connection.ExecuteScalarAsync<long>(new CommandDefinition(
            """
            insert into rounds (room_code, round_number, theme_question, theme_low_label, theme_high_label,
                                theme_pack, value, boosted_ids)
            values (@roomCode, @number, @question, @lowLabel, @highLabel, @pack, @value, @boosted)
            returning id
            """,
            new
            {
                roomCode,
                number,
                question = theme.Question,
                lowLabel = theme.LowLabel,
                highLabel = theme.HighLabel,
                pack = theme.Pack,
                value = (short)value,
                boosted = boostedIds.ToArray(),
            },
            transaction));

    public Task<long> InsertClueAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long roundId,
        Guid? teamId,
        Guid clueGiverId) =>
        connection.ExecuteScalarAsync<long>(new CommandDefinition(
            """
            insert into clues (round_id, team_id, clue_giver_id)
            values (@roundId, @teamId, @clueGiverId)
            returning id
            """,
            new { roundId, teamId, clueGiverId },
            transaction));

    public Task SaveClueAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Clue clue) =>
        connection.ExecuteAsync(new CommandDefinition(
            """
            update clues
            set clue         = @Text,
                points       = @Points,
                voided       = @Voided,
                submitted_at = case when @Text is null then submitted_at else coalesce(submitted_at, now()) end
            where id = @Id
            """,
            new { clue.Text, clue.Points, clue.Voided, clue.Id },
            transaction));

    public Task<long> InsertGuessAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long roundId,
        Guid playerId,
        int? value,
        int points) =>
        connection.ExecuteScalarAsync<long>(new CommandDefinition(
            """
            insert into guesses (round_id, player_id, guess, points)
            values (@roundId, @playerId, @value, @points)
            returning id
            """,
            new { roundId, playerId, value = (short?)value, points },
            transaction));

    public Task CompleteRoundAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, long roundId) =>
        connection.ExecuteAsync(new CommandDefinition(
            "update rounds set completed_at = now() where id = @roundId",
            new { roundId },
            transaction));

    /// <summary>Wipes a room's round history. Clues and guesses go with it.</summary>
    public Task DeleteRoundsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string roomCode) =>
        connection.ExecuteAsync(new CommandDefinition(
            "delete from rounds where room_code = @roomCode",
            new { roomCode },
            transaction));

    // --- row shapes ---------------------------------------------------

    // Arrays come back as comma-joined text (array_to_string) because Dapper's constructor
    // matching sees a Postgres array as System.Array and will not bind it to string[] or Guid[].
    private sealed record RoomRow(
        string Code,
        string Game,
        string Phase,
        string Mode,
        int TotalRounds,
        string EnabledPacks,
        int CurrentRound,
        Guid? HostId,
        Guid? LastClueGiverId);

    private static IEnumerable<string> SplitList(string? joined) =>
        string.IsNullOrEmpty(joined) ? [] : joined.Split(',', StringSplitOptions.RemoveEmptyEntries);

    private sealed record PlayerRow(
        Guid Id,
        string Name,
        string Token,
        int Seat,
        string? ConnectionId,
        int Score,
        Guid? TeamId);

    private sealed record TeamRow(Guid Id, int Ordinal, int Score, Guid? LastClueGiverId);

    private sealed record RoundRow(
        long Id,
        int Number,
        string ThemeQuestion,
        string ThemeLowLabel,
        string ThemeHighLabel,
        string ThemePack,
        int Value,
        string BoostedIds);

    private sealed record ClueRow(long Id, Guid? TeamId, Guid? ClueGiverId, string? Text, int? Points, bool Voided);

    private sealed record GuessRow(long Id, Guid PlayerId, int? Value, int Points);
}
