using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace RaceBall.Api.Tests;

/// <summary>
/// Runs the real API against the isolated raceball_test database, which is emptied before the suite.
/// Settings come from testsettings.Local.json (ignored by Git) or the same keys as environment variables.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    public string AuthorityToken { get; private set; } = "";
    private string connection = "";

    public async Task InitializeAsync()
    {
        string file = Path.Combine(AppContext.BaseDirectory, "testsettings.Local.json");
        using var json = JsonDocument.Parse(File.ReadAllText(file));
        var root = json.RootElement;
        connection = root.GetProperty("ConnectionStrings").GetProperty("RaceBall").GetString()!;
        var authority = root.GetProperty("RaceBall").GetProperty("Authorities")[0];
        AuthorityToken = root.GetProperty("TestAuthorityToken").GetString()!;

        await using (var conn = new NpgsqlConnection(connection))
        {
            await conn.OpenAsync();
            await using var reset = new NpgsqlCommand("DROP SCHEMA public CASCADE; CREATE SCHEMA public;", conn);
            await reset.ExecuteNonQueryAsync();
        }

        // Environment variables override the developer's appsettings.Local.json of the API project.
        Environment.SetEnvironmentVariable("ConnectionStrings__RaceBall", connection);
        Environment.SetEnvironmentVariable("RaceBall__Authorities__0__Id", authority.GetProperty("Id").GetString());
        Environment.SetEnvironmentVariable("RaceBall__Authorities__0__Name", authority.GetProperty("Name").GetString());
        Environment.SetEnvironmentVariable("RaceBall__Authorities__0__TokenSha256", authority.GetProperty("TokenSha256").GetString());
        Environment.SetEnvironmentVariable("RaceBall__AnonymousRequestsPerMinute", "10000");
        Factory = new WebApplicationFactory<Program>();
        _ = Factory.Server;   // starts the host, applies migrations and registers the authority
    }

    public Task DisposeAsync()
    {
        Factory.Dispose();
        return Task.CompletedTask;
    }

    public HttpClient Client(string? token = null)
    {
        var client = Factory.CreateClient();
        if (token != null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public HttpClient Authority() => Client(AuthorityToken);

    public async Task<T> Scalar<T>(string sql, params (string name, object value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(connection);
        await conn.OpenAsync();
        await using var command = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public static string NewId() => Guid.NewGuid().ToString("N");

    /// <summary>Creates a device player and returns a client authenticated as that player.</summary>
    public async Task<(HttpClient client, JsonElement profile)> NewPlayer(string name = "Tester", string alias = "")
    {
        string token = NewToken();
        var response = await Client().PostAsJsonAsync("/v1/profiles", new { token, displayName = name, description = "", localAlias = alias });
        response.EnsureSuccessStatusCode();
        return (Client(token), await response.Content.ReadFromJsonAsync<JsonElement>());
    }
}

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>;
