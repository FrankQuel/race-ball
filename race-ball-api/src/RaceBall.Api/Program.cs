using System.Threading.RateLimiting;
using Dapper;
using Microsoft.AspNetCore.Authentication;
using Npgsql;
using RaceBall.Api.Endpoints;
using RaceBall.Api.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
// Secrets stay outside Git: appsettings.Local.json (ignored) or environment variables such as
// ConnectionStrings__RaceBall and RaceBall__Authorities__0__TokenSha256.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);
builder.Configuration.AddEnvironmentVariables();

string connection = builder.Configuration.GetConnectionString("RaceBall")
    ?? throw new InvalidOperationException("Set ConnectionStrings:RaceBall.");
builder.Services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connection).Build());

builder.Services.AddAuthentication(TokenAuthHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, TokenAuthHandler>(TokenAuthHandler.SchemeName, null);
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Player", p => p.RequireRole("player"));
    options.AddPolicy("Authority", p => p.RequireRole("authority"));
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    int perMinute = builder.Configuration.GetValue("RaceBall:AnonymousRequestsPerMinute", 120);
    options.AddPolicy("anonymous", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.AddProblemDetails();
builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(o => o.SerializerOptions.PropertyNameCaseInsensitive = true);

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// Unique violations from racing requests surface as 409 instead of 500.
app.Use(async (http, next) =>
{
    try { await next(http); }
    catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation && !http.Response.HasStarted)
    {
        await Results.Problem(detail: "The record already exists.", statusCode: 409).ExecuteAsync(http);
    }
});

var db = app.Services.GetRequiredService<NpgsqlDataSource>();
if (app.Configuration.GetValue("RaceBall:ApplyMigrations", true))
    await Migrator.ApplyAsync(db, app.Logger);
await RegisterAuthorities(db, app.Configuration, app.Logger);

app.MapGet("/health", async (NpgsqlDataSource source, CancellationToken ct) =>
{
    await using var conn = await source.OpenConnectionAsync(ct);
    string version = await conn.ExecuteScalarAsync<string>("SELECT max(version) FROM schema_migrations") ?? "none";
    return Results.Ok(new { status = "ok", schema = version });
});
app.MapPlayerEndpoints();
app.MapAuthorityEndpoints();
app.Run();

// Service identities of the dedicated servers. Only the SHA-256 of each token is configured here;
// the token itself lives on the dedicated server as RACE_BALL_API_TOKEN.
static async Task RegisterAuthorities(NpgsqlDataSource db, IConfiguration config, ILogger logger)
{
    await using var conn = await db.OpenConnectionAsync();
    foreach (var entry in config.GetSection("RaceBall:Authorities").GetChildren())
    {
        var id = Guid.Parse(entry["Id"]!);
        byte[] hash = Convert.FromHexString(entry["TokenSha256"]!);
        if (hash.Length != 32) throw new InvalidOperationException("TokenSha256 must be 64 hexadecimal characters.");
        await conn.ExecuteAsync(
            """
            INSERT INTO authorities (authority_id, name, token_hash) VALUES (@id, @name, @hash)
            ON CONFLICT (authority_id) DO UPDATE SET name = EXCLUDED.name, token_hash = EXCLUDED.token_hash, revoked_at = NULL
            """, new { id, name = entry["Name"] ?? "Race Ball authority", hash });
        logger.LogInformation("Authority {Id} registered", id);
    }
}

public partial class Program;
