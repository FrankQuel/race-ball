using Dapper;
using Npgsql;

namespace RaceBall.Api.Infrastructure;

/// <summary>Applies the embedded Migrations/*.sql scripts in name order, each one inside a transaction.</summary>
public static class Migrator
{
    public static async Task ApplyAsync(NpgsqlDataSource db, ILogger logger, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            "CREATE TABLE IF NOT EXISTS schema_migrations (version text PRIMARY KEY, applied_at timestamptz NOT NULL DEFAULT now())",
            cancellationToken: ct));
        // Serialize concurrent API instances that start at the same time.
        await conn.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_lock(727274)", cancellationToken: ct));
        try
        {
            var applied = (await conn.QueryAsync<string>("SELECT version FROM schema_migrations")).ToHashSet();
            var assembly = typeof(Migrator).Assembly;
            foreach (string resource in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".sql")).Order(StringComparer.Ordinal))
            {
                string version = resource.Split('.')[^2];
                if (applied.Contains(version)) continue;
                await using var stream = assembly.GetManifestResourceStream(resource)!;
                string sql = await new StreamReader(stream).ReadToEndAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(ct);
                await conn.ExecuteAsync(new CommandDefinition(sql, transaction: tx, cancellationToken: ct));
                await conn.ExecuteAsync(new CommandDefinition("INSERT INTO schema_migrations (version) VALUES (@version)",
                    new { version }, tx, cancellationToken: ct));
                await tx.CommitAsync(ct);
                logger.LogInformation("Applied migration {Version}", version);
            }
        }
        finally
        {
            await conn.ExecuteAsync("SELECT pg_advisory_unlock(727274)");
        }
    }
}
