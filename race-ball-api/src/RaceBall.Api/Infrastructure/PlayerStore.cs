using System.Data;
using Dapper;
using Npgsql;
using RaceBall.Api.Domain;

namespace RaceBall.Api.Infrastructure;

/// <summary>Shared SQL used by the endpoints. Every method runs inside the caller's transaction.</summary>
public static class PlayerStore
{
    public static string AuthorityIssuer(Guid authorityId) => "authority:" + authorityId.ToString("N");

    /// <summary>Creates player, skin 0, profile, settings and statistics rows for a new identity.</summary>
    public static async Task<Guid> CreatePlayer(NpgsqlConnection conn, IDbTransaction tx, string issuer, string subject,
        string name, string description, CancellationToken ct)
    {
        var playerId = Guid.CreateVersion7();
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO players (player_id) VALUES (@playerId);
            INSERT INTO player_identities (issuer, subject, player_id) VALUES (@issuer, @subject, @playerId);
            INSERT INTO player_skins (player_id, skin_id, reason) VALUES (@playerId, 0, 'default');
            INSERT INTO player_profiles (player_id, display_name, description) VALUES (@playerId, @name, @description);
            INSERT INTO player_settings (player_id) VALUES (@playerId);
            INSERT INTO player_statistics (player_id) VALUES (@playerId);
            """, new { playerId, issuer, subject, name, description }, tx, cancellationToken: ct));
        return playerId;
    }

    /// <summary>Finds or registers the remote player behind an authority account id and keeps its name current.</summary>
    public static async Task<Guid> EnsureAuthorityPlayer(NpgsqlConnection conn, IDbTransaction tx, Guid authorityId,
        string accountId, string name, CancellationToken ct)
    {
        string issuer = AuthorityIssuer(authorityId);
        var existing = await conn.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            "SELECT player_id FROM player_identities WHERE issuer = @issuer AND subject = @accountId FOR UPDATE",
            new { issuer, accountId }, tx, cancellationToken: ct));
        if (existing is not Guid playerId)
            return await CreatePlayer(conn, tx, issuer, accountId, name, "", ct);

        await conn.ExecuteAsync(new CommandDefinition(
            """
            UPDATE player_profiles SET display_name = @name, version = version + 1, updated_at = now()
            WHERE player_id = @playerId AND display_name IS DISTINCT FROM @name
            """, new { playerId, name }, tx, cancellationToken: ct));
        return playerId;
    }

    public static Task Unlock(NpgsqlConnection conn, IDbTransaction tx, Guid playerId, int skinId, string reason,
        string source, CancellationToken ct) =>
        conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO player_skins (player_id, skin_id, reason, source_id) VALUES (@playerId, @skinId, @reason, @source)
            ON CONFLICT (player_id, skin_id) DO NOTHING
            """, new { playerId, skinId = (short)skinId, reason, source }, tx, cancellationToken: ct));

    public static async Task<ProfileResponse?> Profile(NpgsqlConnection conn, Guid playerId, CancellationToken ct,
        IDbTransaction? tx = null)
    {
        var row = await conn.QuerySingleOrDefaultAsync<(string name, string description, short equipped, long version)>(
            new CommandDefinition(
                "SELECT display_name, description, equipped_skin_id, version FROM player_profiles WHERE player_id = @playerId",
                new { playerId }, tx, cancellationToken: ct));
        if (row.name is null) return null;
        var owned = await OwnedSkins(conn, playerId, ct, tx);
        return new ProfileResponse(playerId, row.name, row.description, row.equipped, row.version, owned);
    }

    public static async Task<int[]> OwnedSkins(NpgsqlConnection conn, Guid playerId, CancellationToken ct, IDbTransaction? tx = null) =>
        (await conn.QueryAsync<short>(new CommandDefinition(
            "SELECT skin_id FROM player_skins WHERE player_id = @playerId ORDER BY skin_id",
            new { playerId }, tx, cancellationToken: ct))).Select(s => (int)s).ToArray();
}
