using System.Security.Claims;
using System.Text.Json;
using Dapper;
using Npgsql;
using RaceBall.Api.Domain;
using RaceBall.Api.Infrastructure;
using static RaceBall.Api.Endpoints.PlayerEndpoints;

namespace RaceBall.Api.Endpoints;

public static class AuthorityEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void MapAuthorityEndpoints(this IEndpointRouteBuilder app)
    {
        var authority = app.MapGroup("/v1/authority").RequireAuthorization("Authority");
        authority.MapPost("/players", RegisterPlayer);
        authority.MapPost("/race-results", (OfficialResultDto r, ClaimsPrincipal u, NpgsqlDataSource db, ILoggerFactory l, CancellationToken ct)
            => Commit(r, false, u, db, l, ct));
        authority.MapPost("/tournament-results", (OfficialResultDto r, ClaimsPrincipal u, NpgsqlDataSource db, ILoggerFactory l, CancellationToken ct)
            => Commit(r, true, u, db, l, ct));

        app.MapGet("/v1/leaderboard", Leaderboard).RequireRateLimiting("anonymous");
        app.MapGet("/v1/leaderboard/position/{playerId:guid}", Position).RequireRateLimiting("anonymous");
    }

    private static async Task<IResult> RegisterPlayer(AuthorityPlayerRequest body, ClaimsPrincipal user, NpgsqlDataSource db,
        CancellationToken ct)
    {
        if (!ResultValidator.ValidAccountId(body.Id)) return Problem(400, "Invalid authority account id.");
        string name = (body.Name ?? "").Trim();
        if (!ResultValidator.ValidName(name)) return Problem(400, "Invalid driver name.");
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        Guid playerId = await PlayerStore.EnsureAuthorityPlayer(conn, tx, user.AuthorityId(), body.Id, name, ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new AuthorityPlayerResponse(body.Id, playerId));
    }

    /// <summary>
    /// Idempotent official write (guide section 4): validate, take the receipt by (authority, key), then record the
    /// race or tournament, statistics, rewards and credits in one transaction. A replay with the same canonical hash
    /// returns the stored receipt; a different payload under the same key is a conflict.
    /// </summary>
    private static async Task<IResult> Commit(OfficialResultDto result, bool ranked, ClaimsPrincipal user,
        NpgsqlDataSource db, ILoggerFactory loggers, CancellationToken ct)
    {
        if (ResultValidator.Check(result, ranked) is { } invalid) return Problem(422, invalid);
        Guid authorityId = user.AuthorityId();
        byte[] hash = ResultValidator.CanonicalHash(result);

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        // A concurrent request with the same key waits here until the first one commits or rolls back.
        var claimed = await conn.ExecuteScalarAsync<DateTime?>(new CommandDefinition(
            """
            INSERT INTO result_receipts (authority_id, result_key, payload_hash, response)
            VALUES (@authorityId, @key, @hash, '{}') ON CONFLICT DO NOTHING RETURNING committed_at
            """, new { authorityId, key = result.Id, hash }, tx, cancellationToken: ct));

        if (claimed is not DateTime committedUtc)
        {
            var stored = await conn.QuerySingleAsync<(byte[] hash, string response)>(new CommandDefinition(
                "SELECT payload_hash, response::text FROM result_receipts WHERE authority_id = @authorityId AND result_key = @key",
                new { authorityId, key = result.Id }, tx, cancellationToken: ct));
            if (stored.hash.AsSpan().SequenceEqual(hash))
            {
                var receipt = JsonSerializer.Deserialize<ResultReceipt>(stored.response, Json)!;
                await tx.CommitAsync(ct);
                return Results.Ok(receipt with { Replayed = true });
            }
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO result_conflicts (authority_id, result_key, stored_hash, received_hash)
                VALUES (@authorityId, @key, @stored, @hash)
                """, new { authorityId, key = result.Id, stored = stored.hash, hash }, tx, cancellationToken: ct));
            await tx.CommitAsync(ct);
            loggers.CreateLogger("RaceBall.Results").LogWarning("Conflicting payload for result {Key}", result.Id);
            return Problem(409, "This result key was already committed with different content.");
        }

        var committedAt = new DateTimeOffset(DateTime.SpecifyKind(committedUtc, DateTimeKind.Utc));
        var recordedAt = DateTimeOffset.Parse(result.RecordedUtc).ToUniversalTime();
        var players = new Dictionary<string, Guid>();
        // Consistent lock order across concurrent results: by authority account id.
        foreach (var driver in result.Drivers.OrderBy(d => d.Id, StringComparer.Ordinal))
            players[driver.Id] = await PlayerStore.EnsureAuthorityPlayer(conn, tx, authorityId, driver.Id, driver.Name, ct);

        if (ranked) await RecordTournament(conn, tx, authorityId, result, players, recordedAt, ct);
        else await RecordRace(conn, tx, result, players, recordedAt, ct);

        var credits = new List<CreditDto>();
        foreach (var driver in result.Drivers)
        {
            var c = await conn.QuerySingleAsync<(long online, long completed, long wins)>(new CommandDefinition(
                "SELECT online_finished, completed, wins FROM player_statistics WHERE player_id = @id",
                new { id = players[driver.Id] }, tx, cancellationToken: ct));
            credits.Add(new CreditDto(driver.Id, c.online, c.completed, c.wins));
        }
        var receiptOut = new ResultReceipt(result.Id, false, committedAt, credits.ToArray());
        await conn.ExecuteAsync(new CommandDefinition(
            "UPDATE result_receipts SET response = @response::jsonb WHERE authority_id = @authorityId AND result_key = @key",
            new { response = JsonSerializer.Serialize(receiptOut, Json), authorityId, key = result.Id }, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);   // credits are published only after this commit
        return Results.Ok(receiptOut);
    }

    private static int? HeatPlace(OfficialResultDto r, OfficialDriverDto driver, int heat)
    {
        int time = driver.Splits[heat];
        if (time < 0) return null;
        return 1 + r.Drivers.Count(other => other.Splits[heat] >= 0 && other.Splits[heat] < time);
    }

    private static async Task InsertRace(NpgsqlConnection conn, NpgsqlTransaction tx, OfficialResultDto r, string raceKey,
        string mode, int track, Guid? tournamentId, int? heat, Dictionary<string, Guid> players, DateTimeOffset recordedAt,
        Func<OfficialDriverDto, int?> place, CancellationToken ct)
    {
        var racePk = Guid.CreateVersion7();
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO races (race_pk, race_key, session_id, tournament_id, heat, mode, track_id, finished_at, status)
            VALUES (@racePk, @raceKey, @sessionId, @tournamentId, @heat, @mode, @track, @recordedAt, 'finished')
            """, new
            {
                racePk, raceKey, sessionId = Guid.ParseExact(r.SessionId, "N"), tournamentId,
                heat = (short?)heat, mode, track = (short)track, recordedAt
            }, tx, cancellationToken: ct));
        for (int slot = 0; slot < r.Drivers.Length; slot++)
        {
            var d = r.Drivers[slot];
            int time = d.Splits[heat ?? 0];
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO race_participants (race_pk, player_id, slot, skin_id, name_snapshot)
                VALUES (@racePk, @playerId, @slot, @skin, @name);
                INSERT INTO race_results (race_pk, player_id, status, time_ms, place, trust, recorded_at)
                VALUES (@racePk, @playerId, @status, @time, @place, 'authority', @recordedAt);
                """, new
                {
                    racePk, playerId = players[d.Id], slot = (short)slot, skin = (short)d.Skin, name = d.Name,
                    status = time >= 0 ? "finished" : "dnf", time = time >= 0 ? time : (int?)null,
                    place = (short?)place(d), recordedAt
                }, tx, cancellationToken: ct));
        }
    }

    private static async Task RecordRace(NpgsqlConnection conn, NpgsqlTransaction tx, OfficialResultDto r,
        Dictionary<string, Guid> players, DateTimeOffset recordedAt, CancellationToken ct)
    {
        await InsertRace(conn, tx, r, r.Id, "online", r.Track, null, null, players, recordedAt,
            d => d.Completed ? d.Place : null, ct);
        foreach (var d in r.Drivers.Where(d => d.Completed).OrderBy(d => players[d.Id]))
        {
            await conn.ExecuteAsync(new CommandDefinition(
                "UPDATE player_statistics SET online_finished = online_finished + 1, version = version + 1 WHERE player_id = @id",
                new { id = players[d.Id] }, tx, cancellationToken: ct));
            await PlayerStore.Unlock(conn, tx, players[d.Id], 5, "authority", r.Id, ct);
        }
    }

    private static async Task RecordTournament(NpgsqlConnection conn, NpgsqlTransaction tx, Guid authorityId,
        OfficialResultDto r, Dictionary<string, Guid> players, DateTimeOffset recordedAt, CancellationToken ct)
    {
        var tournamentId = Guid.CreateVersion7();
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO tournaments (tournament_id, session_id, authority_id, ruleset, finished_at, status, official_key)
            VALUES (@tournamentId, @sessionId, @authorityId, 1, @recordedAt, 'finished', @key)
            """, new { tournamentId, sessionId = Guid.ParseExact(r.SessionId, "N"), authorityId, recordedAt, key = r.Id },
            tx, cancellationToken: ct));

        // Rotation 0â€“3: Neon Skyway, Cyber City, Volcanic Tech Arena, Cosmic Circuit.
        for (int heat = 0; heat < 4; heat++)
        {
            int h = heat;
            await InsertRace(conn, tx, r, r.Id + "/" + heat, "ranked", heat, tournamentId, heat, players, recordedAt,
                d => HeatPlace(r, d, h), ct);
        }

        foreach (var d in r.Drivers.OrderBy(d => players[d.Id]))
        {
            Guid id = players[d.Id];
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO tournament_participants (tournament_id, player_id, status, total_ms, place, points)
                VALUES (@tournamentId, @id, @status, @total, @place, @points);
                UPDATE player_statistics SET
                    tournaments = tournaments + 1,
                    completed = completed + @completed,
                    wins = wins + @win, seconds = seconds + @second, thirds = thirds + @third,
                    points = points + @points,
                    best_total_ms = CASE WHEN @completed = 1 THEN LEAST(best_total_ms, @total) ELSE best_total_ms END,
                    version = version + 1
                WHERE player_id = @id;
                """, new
                {
                    tournamentId, id,
                    status = d.Completed ? "completed" : "dnf",
                    total = d.Completed ? d.TotalMilliseconds : (int?)null,
                    place = d.Completed ? (short?)d.Place : null,
                    points = d.Points,
                    completed = d.Completed ? 1 : 0,
                    win = d.Completed && d.Place == 1 ? 1 : 0,
                    second = d.Completed && d.Place == 2 ? 1 : 0,
                    third = d.Completed && d.Place == 3 ? 1 : 0
                }, tx, cancellationToken: ct));

            var stats = await conn.QuerySingleAsync<(long completed, long wins)>(new CommandDefinition(
                "SELECT completed, wins FROM player_statistics WHERE player_id = @id", new { id }, tx, cancellationToken: ct));
            if (stats.completed > 0) await PlayerStore.Unlock(conn, tx, id, 6, "authority", r.Id, ct);
            if (stats.wins >= 1) await PlayerStore.Unlock(conn, tx, id, 7, "authority", r.Id, ct);
            if (stats.wins >= 3) await PlayerStore.Unlock(conn, tx, id, 8, "authority", r.Id, ct);
        }
    }

    private const string Ranked =
        """
        WITH ranked AS (
            SELECT e.*, COALESCE(e.best_total_ms, 2147483647) AS best_key,
                   ROW_NUMBER() OVER (ORDER BY e.points DESC, e.wins DESC, COALESCE(e.best_total_ms, 2147483647), e.player_id) AS position
            FROM leaderboard_entries e
        )
        """;

    private static async Task<IResult> Leaderboard(ClaimsPrincipal user, NpgsqlDataSource db, string? cursor, int? limit,
        string? search, CancellationToken ct)
    {
        int size = Math.Clamp(limit ?? 30, 1, 100);
        long after = 0;
        if (!string.IsNullOrEmpty(cursor) && (!Cursor.TryDecode(cursor, out var parts) || parts.Length != 1 || !long.TryParse(parts[0], out after)))
            return Problem(400, "Invalid cursor.");
        string? pattern = string.IsNullOrWhiteSpace(search) ? null
            : "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        Guid? authority = user.AuthorityIdOrNull();

        await using var conn = await db.OpenConnectionAsync(ct);
        // The ordering matches AuthorityStore.Board; the cursor is the last position returned.
        var rows = (await conn.QueryAsync<LeaderboardRow>(new CommandDefinition(Ranked +
            """
            SELECT COALESCE(i.subject, r.player_id::text) AS Id, r.player_id AS PlayerId, r.display_name AS Name,
                   r.tournaments, r.completed, r.wins, r.seconds, r.thirds, COALESCE(r.best_total_ms, 0) AS Best,
                   r.points, r.online_finished AS Online, r.position
            FROM ranked r
            LEFT JOIN player_identities i ON i.player_id = r.player_id AND i.issuer = @issuer
            WHERE r.position > @after AND (@pattern::text IS NULL OR r.display_name ILIKE @pattern)
            ORDER BY r.position
            LIMIT @take
            """, new
            {
                after, pattern, take = size + 1,
                issuer = authority is Guid a ? PlayerStore.AuthorityIssuer(a) : ""
            }, cancellationToken: ct))).ToArray();
        string? next = rows.Length > size ? Cursor.Encode(rows[size - 1].Position.ToString()) : null;
        return Results.Ok(new Page<LeaderboardRow>(rows.Take(size).ToArray(), next));
    }

    private static async Task<IResult> Position(Guid playerId, NpgsqlDataSource db, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var row = await conn.QuerySingleOrDefaultAsync<LeaderboardRow>(new CommandDefinition(Ranked +
            """
            SELECT r.player_id::text AS Id, r.player_id AS PlayerId, r.display_name AS Name, r.tournaments, r.completed,
                   r.wins, r.seconds, r.thirds, COALESCE(r.best_total_ms, 0) AS Best, r.points,
                   r.online_finished AS Online, r.position
            FROM ranked r WHERE r.player_id = @playerId
            """, new { playerId }, cancellationToken: ct));
        return row is null ? Results.NotFound() : Results.Ok(row);
    }
}
