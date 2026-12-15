using System.Security.Claims;
using System.Text.Json;
using Dapper;
using Npgsql;
using RaceBall.Api.Domain;
using RaceBall.Api.Infrastructure;

namespace RaceBall.Api.Endpoints;

public static class PlayerEndpoints
{
    public static void MapPlayerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/skins", Skins);
        app.MapPost("/v1/profiles", CreateProfile).RequireRateLimiting("anonymous");

        var me = app.MapGroup("/v1/me").RequireAuthorization("Player");
        me.MapGet("/profile", GetProfile);
        me.MapPatch("/profile", PatchProfile);
        me.MapPost("/legacy-link", LegacyLink);
        me.MapPut("/equipped-skin", Equip);
        me.MapGet("/settings", GetSettings);
        me.MapPatch("/settings", PatchSettings);
        me.MapGet("/progress", Progress);
        me.MapGet("/stats", Stats);
        me.MapPost("/individual-results", IndividualResult);
        me.MapGet("/history", History);
    }

    private static async Task<IResult> Skins(NpgsqlDataSource db, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var rows = await conn.QueryAsync<(short id, string code, string name, short rule)>(new CommandDefinition(
            "SELECT skin_id, code, name, rule_version FROM skins ORDER BY skin_id", cancellationToken: ct));
        return Results.Ok(rows.Select(r => new SkinDto(r.id, r.code, r.name, r.rule)));
    }

    private static string? CleanName(string? raw, out string name)
    {
        name = (raw ?? "").Trim();
        return ResultValidator.ValidName(name) ? null : "Use 1 to 20 letters, numbers, spaces, periods, dashes or underscores.";
    }

    private static string? CleanDescription(string? raw, out string description)
    {
        description = (raw ?? "").Trim();
        return description.Length <= 120 ? null : "The description allows 120 characters.";
    }

    private static async Task<IResult> CreateProfile(CreateProfileRequest body, NpgsqlDataSource db, CancellationToken ct)
    {
        if (!Tokens.WellFormed(body.Token)) return Problem(400, "The device token must be 64 hexadecimal characters.");
        if (CleanName(body.DisplayName, out string name) is { } nameError) return Problem(400, nameError);
        if (CleanDescription(body.Description, out string description) is { } descriptionError) return Problem(400, descriptionError);
        string alias = (body.LocalAlias ?? "").Trim().ToLowerInvariant();
        if (alias.Length > 0 && !ResultValidator.ValidAlias(alias)) return Problem(400, "The local alias must be 32 hexadecimal digits.");

        string subject = Tokens.Hex(Tokens.Digest(body.Token));
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        // Idempotent per subject: repeating the creation with the same token returns the same player.
        var existing = await conn.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            "SELECT player_id FROM player_identities WHERE issuer = @issuer AND subject = @subject",
            new { issuer = TokenAuthHandler.DeviceIssuer, subject }, tx, cancellationToken: ct));
        if (existing is Guid known)
        {
            await tx.CommitAsync(ct);
            return Results.Ok(await PlayerStore.Profile(conn, known, ct));
        }

        Guid playerId = await PlayerStore.CreatePlayer(conn, tx, TokenAuthHandler.DeviceIssuer, subject, name, description, ct);
        if (alias.Length > 0 && await LinkAlias(conn, tx, playerId, alias, ct) is { } conflict)
            return conflict;   // rolled back on dispose
        await tx.CommitAsync(ct);
        return Results.Created("/v1/me/profile", await PlayerStore.Profile(conn, playerId, ct));
    }

    private static async Task<IResult?> LinkAlias(NpgsqlConnection conn, NpgsqlTransaction tx, Guid playerId, string alias,
        CancellationToken ct)
    {
        var owner = await conn.QuerySingleAsync<Guid>(new CommandDefinition(
            """
            INSERT INTO player_aliases (alias_kind, alias, player_id) VALUES ('local-profile', @alias, @playerId)
            ON CONFLICT (alias_kind, alias) DO UPDATE SET alias = EXCLUDED.alias
            RETURNING player_id
            """, new { alias, playerId }, tx, cancellationToken: ct));
        // A name or alias never proves identity: an alias held by someone else needs an authorized decision.
        return owner == playerId ? null : Problem(409, "This local profile is already linked to another remote player.");
    }

    private static async Task<IResult> GetProfile(ClaimsPrincipal user, HttpContext http, NpgsqlDataSource db, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var profile = await PlayerStore.Profile(conn, user.PlayerId(), ct);
        if (profile is null) return Results.NotFound();
        http.Response.Headers.ETag = $"\"{profile.Version}\"";
        return Results.Ok(profile);
    }

    private static long? IfMatch(HttpContext http)
    {
        string raw = http.Request.Headers.IfMatch.ToString().Replace("W/", "").Trim('"', ' ');
        return long.TryParse(raw, out long version) ? version : null;
    }

    private static async Task<IResult> PatchProfile(ProfilePatch body, ClaimsPrincipal user, HttpContext http,
        NpgsqlDataSource db, CancellationToken ct)
    {
        if (IfMatch(http) is not long version) return Problem(428, "Send If-Match with the profile version.");
        string? name = null, description = null;
        if (body.DisplayName is not null && CleanName(body.DisplayName, out name) is { } nameError) return Problem(400, nameError);
        if (body.Description is not null && CleanDescription(body.Description, out description) is { } error) return Problem(400, error);

        await using var conn = await db.OpenConnectionAsync(ct);
        int changed = await conn.ExecuteAsync(new CommandDefinition(
            """
            UPDATE player_profiles
            SET display_name = COALESCE(@name, display_name), description = COALESCE(@description, description),
                version = version + 1, updated_at = now()
            WHERE player_id = @playerId AND version = @version
            """, new { playerId = user.PlayerId(), name, description, version }, cancellationToken: ct));
        var profile = await PlayerStore.Profile(conn, user.PlayerId(), ct);
        if (profile is null) return Results.NotFound();
        http.Response.Headers.ETag = $"\"{profile.Version}\"";
        return changed == 1 ? Results.Ok(profile) : Problem(412, "The profile changed on another device.", profile);
    }

    private static async Task<IResult> LegacyLink(LegacyLinkRequest body, ClaimsPrincipal user, NpgsqlDataSource db,
        CancellationToken ct)
    {
        string alias = (body.LocalAlias ?? "").Trim().ToLowerInvariant();
        if (!ResultValidator.ValidAlias(alias)) return Problem(400, "The local alias must be 32 hexadecimal digits.");
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        if (await LinkAlias(conn, tx, user.PlayerId(), alias, ct) is { } conflict) return conflict;
        await tx.CommitAsync(ct);
        return Results.Ok(new { localAlias = alias, playerId = user.PlayerId() });
    }

    private static async Task<IResult> Equip(EquipRequest body, ClaimsPrincipal user, HttpContext http, NpgsqlDataSource db,
        CancellationToken ct)
    {
        if (body.SkinId is < 0 or > 8) return Problem(400, "Unknown skin.");
        await using var conn = await db.OpenConnectionAsync(ct);
        var playerId = user.PlayerId();
        bool owned = await conn.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT EXISTS (SELECT 1 FROM player_skins WHERE player_id = @playerId AND skin_id = @skin)",
            new { playerId, skin = (short)body.SkinId }, cancellationToken: ct));
        if (!owned) return Problem(403, "This skin is locked for the player.");
        int changed = await conn.ExecuteAsync(new CommandDefinition(
            """
            UPDATE player_profiles SET equipped_skin_id = @skin, version = version + 1, updated_at = now()
            WHERE player_id = @playerId AND version = @version
            """, new { playerId, skin = (short)body.SkinId, body.Version }, cancellationToken: ct));
        var profile = await PlayerStore.Profile(conn, playerId, ct);
        http.Response.Headers.ETag = $"\"{profile!.Version}\"";
        return changed == 1 ? Results.Ok(profile) : Problem(412, "The profile changed on another device.", profile);
    }

    private static async Task<IResult> GetSettings(ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var row = await conn.QuerySingleAsync<(short schema, string json, long version)>(new CommandDefinition(
            "SELECT schema_version, settings::text, version FROM player_settings WHERE player_id = @playerId",
            new { playerId = user.PlayerId() }, cancellationToken: ct));
        return Results.Ok(new SettingsResponse(row.schema, JsonDocument.Parse(row.json).RootElement, row.version));
    }

    /// <summary>Portable preferences only. Volume, resolution and controls stay on each device by default.</summary>
    private static readonly HashSet<string> PortableSettings = ["bloom", "motionBlur", "language", "cameraSensitivity"];

    private static async Task<IResult> PatchSettings(SettingsPatch body, ClaimsPrincipal user, NpgsqlDataSource db,
        CancellationToken ct)
    {
        if (body.Settings.ValueKind != JsonValueKind.Object) return Problem(400, "settings must be a JSON object.");
        foreach (var property in body.Settings.EnumerateObject())
        {
            if (!PortableSettings.Contains(property.Name)) return Problem(400, $"'{property.Name}' is not a portable setting.");
            bool valid = property.Value.ValueKind switch
            {
                JsonValueKind.True or JsonValueKind.False => property.Name is "bloom" or "motionBlur",
                JsonValueKind.String => property.Name == "language" && property.Value.GetString()!.Length <= 16,
                JsonValueKind.Number => property.Name == "cameraSensitivity" && property.Value.TryGetDouble(out double v) && v is >= 0.1 and <= 10,
                _ => false
            };
            if (!valid) return Problem(400, $"'{property.Name}' has an invalid value.");
        }

        await using var conn = await db.OpenConnectionAsync(ct);
        var rows = await conn.QueryAsync<(short schema, string json, long version)>(new CommandDefinition(
            """
            UPDATE player_settings SET settings = settings || @json::jsonb, version = version + 1
            WHERE player_id = @playerId AND version = @version
            RETURNING schema_version, settings::text, version
            """, new { playerId = user.PlayerId(), json = body.Settings.GetRawText(), body.Version }, cancellationToken: ct));
        var updated = rows.FirstOrDefault();
        if (updated.json is null) return Problem(412, "The settings changed on another device.");
        return Results.Ok(new SettingsResponse(updated.schema, JsonDocument.Parse(updated.json).RootElement, updated.version));
    }

    private static async Task<IResult> Progress(ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var playerId = user.PlayerId();
        var tracks = await conn.QueryAsync<(short track, string title, long attempts, long finished, int? best)>(new CommandDefinition(
            """
            SELECT t.track_id, t.title, COALESCE(p.attempts, 0), COALESCE(p.finished, 0), p.best_ms
            FROM tracks t LEFT JOIN player_track_progress p ON p.track_id = t.track_id AND p.player_id = @playerId
            ORDER BY t.track_id
            """, new { playerId }, cancellationToken: ct));
        var profile = await PlayerStore.Profile(conn, playerId, ct);
        return Results.Ok(new ProgressResponse(
            tracks.Select(t => new TrackProgressDto(t.track, t.title, t.attempts, t.finished, t.best)).ToArray(),
            profile!.OwnedSkins, profile.EquippedSkinId));
    }

    private static async Task<IResult> Stats(ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var s = await conn.QuerySingleAsync<StatsResponse>(new CommandDefinition(
            """
            SELECT tournaments, completed, wins, seconds, thirds, points, online_finished AS OnlineFinished,
                   best_total_ms AS BestTotalMs
            FROM player_statistics WHERE player_id = @playerId
            """, new { playerId = user.PlayerId() }, cancellationToken: ct));
        return Results.Ok(s);
    }

    /// <summary>Personal Single Player result. It updates personal records and skins 1â€“4 only; it has no
    /// competitive effect. Idempotent per player and race id.</summary>
    private static async Task<IResult> IndividualResult(IndividualResultRequest body, ClaimsPrincipal user,
        NpgsqlDataSource db, CancellationToken ct)
    {
        if (!ResultValidator.ValidAccountId(body.RaceId)) return Problem(400, "Invalid race id.");
        if (body.Track is < 0 or > 3) return Problem(400, "Unknown track.");
        if (body.Milliseconds < 0 || (body.Completed && body.Milliseconds == 0)) return Problem(400, "Invalid time.");
        if (!DateTimeOffset.TryParse(body.RecordedUtc, out var recordedLocal)) return Problem(400, "recordedUtc must be ISO-8601.");
        var recordedAt = recordedLocal.ToUniversalTime();

        var playerId = user.PlayerId();
        string raceKey = $"single/{playerId:N}/{body.RaceId}";
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var racePk = Guid.CreateVersion7();
        bool inserted = await conn.ExecuteScalarAsync<Guid?>(new CommandDefinition(
            """
            INSERT INTO races (race_pk, race_key, mode, track_id, finished_at, status)
            VALUES (@racePk, @raceKey, 'single', @track, @recordedAt, 'finished')
            ON CONFLICT (race_key) DO NOTHING RETURNING race_pk
            """, new { racePk, raceKey, track = (short)body.Track, recordedAt }, tx, cancellationToken: ct)) is not null;

        if (!inserted)
        {
            var previous = await conn.QuerySingleAsync<(short track, string status, int? time)>(new CommandDefinition(
                """
                SELECT r.track_id, rr.status, rr.time_ms FROM races r JOIN race_results rr USING (race_pk)
                WHERE r.race_key = @raceKey
                """, new { raceKey }, tx, cancellationToken: ct));
            bool same = previous.track == body.Track && (previous.status == "finished") == body.Completed
                && (!body.Completed || previous.time == body.Milliseconds);
            if (!same) return Problem(409, "This race id was already recorded with different content.");
        }
        else
        {
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO race_participants (race_pk, player_id, slot, skin_id, name_snapshot)
                SELECT @racePk, @playerId, 0, equipped_skin_id, display_name FROM player_profiles WHERE player_id = @playerId;
                INSERT INTO race_results (race_pk, player_id, status, time_ms, trust, recorded_at)
                VALUES (@racePk, @playerId, @status, @time, 'personal', @recordedAt);
                INSERT INTO player_track_progress (player_id, track_id, attempts, finished, best_ms)
                VALUES (@playerId, @track, 1, @finished, @time)
                ON CONFLICT (player_id, track_id) DO UPDATE SET
                    attempts = player_track_progress.attempts + 1,
                    finished = player_track_progress.finished + EXCLUDED.finished,
                    best_ms = LEAST(player_track_progress.best_ms, EXCLUDED.best_ms);
                """, new
                {
                    racePk, playerId, track = (short)body.Track, recordedAt,
                    status = body.Completed ? "finished" : "dnf",
                    time = body.Completed ? body.Milliseconds : (int?)null,
                    finished = body.Completed ? 1 : 0
                }, tx, cancellationToken: ct));
            if (body.Completed)
                await PlayerStore.Unlock(conn, tx, playerId, body.Track + 1, "personal", raceKey, ct);
        }

        var progress = await conn.QuerySingleAsync<(long attempts, long finished, int? best)>(new CommandDefinition(
            "SELECT attempts, finished, best_ms FROM player_track_progress WHERE player_id = @playerId AND track_id = @track",
            new { playerId, track = (short)body.Track }, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
        return Results.Ok(new IndividualReceipt(body.RaceId, !inserted, progress.attempts, progress.finished, progress.best));
    }

    private static async Task<IResult> History(ClaimsPrincipal user, NpgsqlDataSource db, string? cursor, int? limit,
        CancellationToken ct)
    {
        int size = Math.Clamp(limit ?? 20, 1, 50);
        DateTimeOffset? beforeAt = null; Guid? beforePk = null;
        if (!string.IsNullOrEmpty(cursor))
        {
            if (!Cursor.TryDecode(cursor, out var parts) || parts.Length != 2 || !DateTimeOffset.TryParse(parts[0], out var at)
                || !Guid.TryParse(parts[1], out var pk)) return Problem(400, "Invalid cursor.");
            beforeAt = at.ToUniversalTime(); beforePk = pk;
        }
        await using var conn = await db.OpenConnectionAsync(ct);
        var rows = (await conn.QueryAsync<HistoryEntry>(new CommandDefinition(
            """
            SELECT r.race_pk AS RacePk, r.mode, r.track_id::int AS Track, r.heat::int AS Heat, rr.status, rr.time_ms AS TimeMs, rr.place::int AS Place,
                   rr.trust, rr.recorded_at AS RecordedAt
            FROM race_results rr JOIN races r USING (race_pk)
            WHERE rr.player_id = @playerId
              AND (@beforeAt::timestamptz IS NULL OR (rr.recorded_at, rr.race_pk) < (@beforeAt::timestamptz, @beforePk::uuid))
            ORDER BY rr.recorded_at DESC, rr.race_pk DESC
            LIMIT @take
            """, new { playerId = user.PlayerId(), beforeAt, beforePk, take = size + 1 }, cancellationToken: ct))).ToArray();
        string? next = rows.Length > size ? Cursor.Encode(rows[size - 1].RecordedAt.ToString("O"), rows[size - 1].RacePk.ToString()) : null;
        return Results.Ok(new Page<HistoryEntry>(rows.Take(size).ToArray(), next));
    }

    internal static IResult Problem(int status, string detail, object? current = null) =>
        Results.Problem(detail: detail, statusCode: status,
            extensions: current is null ? null : new Dictionary<string, object?> { ["current"] = current });
}

public static class Cursor
{
    public static string Encode(params string[] parts) =>
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(string.Join('|', parts))).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static bool TryDecode(string cursor, out string[] parts)
    {
        parts = [];
        try
        {
            string padded = cursor.Replace('-', '+').Replace('_', '/');
            padded += new string('=', (4 - padded.Length % 4) % 4);
            parts = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(padded)).Split('|');
            return true;
        }
        catch (FormatException) { return false; }
    }
}
