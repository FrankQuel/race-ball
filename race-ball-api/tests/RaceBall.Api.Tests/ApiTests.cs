using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace RaceBall.Api.Tests;

[Collection("api")]
public sealed class ApiTests(ApiFixture api)
{
    private static readonly string[] Names = ["Vega", "Vector", "Apex"];

    private static (string id, string name, int[] splits)[] Drivers(params int[][] splits) =>
        splits.Select((s, i) => (ApiFixture.NewId(), Names[i], s)).ToArray();

    [Fact]
    public async Task Health_reports_applied_schema()
    {
        var health = await api.Client().GetFromJsonAsync<JsonElement>("/health");
        Assert.Equal("001_schema", health.GetProperty("schema").GetString());
    }

    [Fact]
    public async Task Profile_creation_is_idempotent_per_token_and_alias_conflicts()
    {
        string token = ApiFixture.NewToken(), alias = ApiFixture.NewId();
        var body = new { token, displayName = "Nova", description = "", localAlias = alias };
        var first = await api.Client().PostAsJsonAsync("/v1/profiles", body);
        var again = await api.Client().PostAsJsonAsync("/v1/profiles", body);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal((await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("playerId").GetString(),
            (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("playerId").GetString());

        var other = await api.Client().PostAsJsonAsync("/v1/profiles",
            new { token = ApiFixture.NewToken(), displayName = "Nova", description = "", localAlias = alias });
        Assert.Equal(HttpStatusCode.Conflict, other.StatusCode);
    }

    [Fact]
    public async Task Renaming_keeps_identity_and_detects_concurrent_edits()
    {
        var (client, profile) = await api.NewPlayer("Orbit");
        string id = profile.GetProperty("playerId").GetString()!;

        var missing = await client.PatchAsJsonAsync("/v1/me/profile", new { displayName = "Orbit 2" });
        Assert.Equal((HttpStatusCode)428, missing.StatusCode);

        var rename = new HttpRequestMessage(HttpMethod.Patch, "/v1/me/profile") { Content = JsonContent.Create(new { displayName = "Orbit 2", description = "fast" }) };
        rename.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        var renamed = await (await client.SendAsync(rename)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(id, renamed.GetProperty("playerId").GetString());
        Assert.Equal("Orbit 2", renamed.GetProperty("displayName").GetString());
        Assert.Equal(2, renamed.GetProperty("version").GetInt64());

        var stale = new HttpRequestMessage(HttpMethod.Patch, "/v1/me/profile") { Content = JsonContent.Create(new { displayName = "Late" }) };
        stale.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await client.SendAsync(stale)).StatusCode);
    }

    [Fact]
    public async Task Individual_results_are_idempotent_unlock_track_skins_and_keep_the_minimum()
    {
        var (client, _) = await api.NewPlayer("Solo");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/v1/me/equipped-skin", new { skinId = 1, version = 1 })).StatusCode);

        string race = ApiFixture.NewId();
        var result = new { raceId = race, track = 0, milliseconds = 61000, completed = true, recordedUtc = DateTime.UtcNow.ToString("O") };
        var first = await (await client.PostAsJsonAsync("/v1/me/individual-results", result)).Content.ReadFromJsonAsync<JsonElement>();
        var replay = await (await client.PostAsJsonAsync("/v1/me/individual-results", result)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(first.GetProperty("replayed").GetBoolean());
        Assert.True(replay.GetProperty("replayed").GetBoolean());
        Assert.Equal(1, replay.GetProperty("attempts").GetInt64());

        var changed = await client.PostAsJsonAsync("/v1/me/individual-results", result with { milliseconds = 1 } );
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);

        await client.PostAsJsonAsync("/v1/me/individual-results", new { raceId = ApiFixture.NewId(), track = 0, milliseconds = 70000, completed = true, recordedUtc = DateTime.UtcNow.ToString("O") });
        await client.PostAsJsonAsync("/v1/me/individual-results", new { raceId = ApiFixture.NewId(), track = 0, milliseconds = 9000, completed = false, recordedUtc = DateTime.UtcNow.ToString("O") });
        var progress = await client.GetFromJsonAsync<JsonElement>("/v1/me/progress");
        var neon = progress.GetProperty("tracks")[0];
        Assert.Equal(3, neon.GetProperty("attempts").GetInt64());
        Assert.Equal(2, neon.GetProperty("finished").GetInt64());
        Assert.Equal(61000, neon.GetProperty("bestMs").GetInt32());
        Assert.Contains(1, progress.GetProperty("ownedSkins").EnumerateArray().Select(x => x.GetInt32()));

        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/v1/me/equipped-skin", new { skinId = 1, version = 1 })).StatusCode);
        // A personal result never creates competitive progress.
        var stats = await client.GetFromJsonAsync<JsonElement>("/v1/me/stats");
        Assert.Equal(0, stats.GetProperty("points").GetInt64());
    }

    [Fact]
    public async Task Tournament_scores_100_60_30_and_replays_without_double_counting()
    {
        var drivers = Drivers([60000, 61000, 62000, 63000], [61000, 60000, 64000, 65000], [70000, -1, 70000, 70000]);
        var result = Results.Tournament(drivers);
        var authority = api.Authority();

        var first = await authority.PostAsJsonAsync("/v1/authority/tournament-results", result);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var receipt = await first.Content.ReadFromJsonAsync<JsonElement>();
        var replay = await (await authority.PostAsJsonAsync("/v1/authority/tournament-results", result)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(replay.GetProperty("replayed").GetBoolean());
        Assert.Equal(receipt.GetProperty("credits").ToString(), replay.GetProperty("credits").ToString());

        long points = await api.Scalar<long>(
            """
            SELECT s.points FROM player_statistics s JOIN player_identities i USING (player_id)
            WHERE i.subject = @id
            """, ("id", drivers[0].id));
        Assert.Equal(100, points);
        Assert.Equal(60, await api.Scalar<long>("SELECT s.points FROM player_statistics s JOIN player_identities i USING (player_id) WHERE i.subject = @id", ("id", drivers[1].id)));
        // DNF counts as a disputed tournament with zero points and no place.
        Assert.Equal(1, await api.Scalar<long>("SELECT s.tournaments FROM player_statistics s JOIN player_identities i USING (player_id) WHERE i.subject = @id", ("id", drivers[2].id)));
        Assert.Equal(0, await api.Scalar<long>("SELECT s.points FROM player_statistics s JOIN player_identities i USING (player_id) WHERE i.subject = @id", ("id", drivers[2].id)));
        Assert.Equal(4L, await api.Scalar<long>("SELECT count(*) FROM races WHERE race_key LIKE @key", ("key", result.Id + "/%")));

        var credit = receipt.GetProperty("credits").EnumerateArray().Single(c => c.GetProperty("id").GetString() == drivers[0].id);
        Assert.Equal(1, credit.GetProperty("ranked").GetInt64());
        Assert.Equal(1, credit.GetProperty("wins").GetInt64());
        Assert.True(await api.Scalar<bool>("SELECT EXISTS (SELECT 1 FROM player_skins k JOIN player_identities i USING (player_id) WHERE i.subject = @id AND k.skin_id = 7)", ("id", drivers[0].id)));
    }

    [Fact]
    public async Task Concurrent_retries_of_the_same_result_increment_once_and_divergent_payload_conflicts()
    {
        var drivers = Drivers([50000, 50000, 50000, 50000], [51000, 51000, 51000, 51000], [52000, 52000, 52000, 52000]);
        var result = Results.Tournament(drivers);
        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => api.Authority().PostAsJsonAsync("/v1/authority/tournament-results", result)));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(1, await api.Scalar<long>("SELECT s.tournaments FROM player_statistics s JOIN player_identities i USING (player_id) WHERE i.subject = @id", ("id", drivers[0].id)));

        result.RecordedUtc = DateTime.UtcNow.AddMinutes(1).ToString("O");
        var divergent = await api.Authority().PostAsJsonAsync("/v1/authority/tournament-results", result);
        Assert.Equal(HttpStatusCode.Conflict, divergent.StatusCode);
        Assert.Equal(1L, await api.Scalar<long>("SELECT count(*) FROM result_conflicts WHERE result_key = @key", ("key", result.Id)));
    }

    [Fact]
    public async Task Tied_drivers_share_place_and_points()
    {
        var drivers = Drivers([60000, 60000, 60000, 60000], [60000, 60000, 60000, 60000], [61000, 61000, 61000, 61000]);
        var result = Results.Tournament(drivers);
        Assert.Equal(1, result.Drivers[0].Place);
        Assert.Equal(1, result.Drivers[1].Place);
        Assert.Equal(3, result.Drivers[2].Place);
        Assert.Equal(HttpStatusCode.OK, (await api.Authority().PostAsJsonAsync("/v1/authority/tournament-results", result)).StatusCode);
        Assert.Equal(100, await api.Scalar<long>("SELECT s.points FROM player_statistics s JOIN player_identities i USING (player_id) WHERE i.subject = @id", ("id", drivers[1].id)));
    }

    [Fact]
    public async Task Invalid_results_and_wrong_callers_are_rejected()
    {
        var result = Results.Tournament(Drivers([60000, 60000, 60000, 60000], [61000, 61000, 61000, 61000], [62000, 62000, 62000, 62000]));
        result.Drivers[0].Points = 999;
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await api.Authority().PostAsJsonAsync("/v1/authority/tournament-results", result)).StatusCode);

        var bots = Results.Race(1, Drivers([60000], [61000]));
        bots.Drivers[1].Bot = true;
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await api.Authority().PostAsJsonAsync("/v1/authority/race-results", bots)).StatusCode);

        var valid = Results.Race(1, Drivers([60000], [61000]));
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Client().PostAsJsonAsync("/v1/authority/race-results", valid)).StatusCode);
        var (player, _) = await api.NewPlayer("Cheater");
        Assert.Equal(HttpStatusCode.Forbidden, (await player.PostAsJsonAsync("/v1/authority/race-results", valid)).StatusCode);
    }

    [Fact]
    public async Task Private_race_counts_online_finish_and_unlocks_skin_5()
    {
        var drivers = Drivers([60000], [-1]);
        var receipt = await (await api.Authority().PostAsJsonAsync("/v1/authority/race-results", Results.Race(2, drivers))).Content.ReadFromJsonAsync<JsonElement>();
        var credits = receipt.GetProperty("credits").EnumerateArray().ToDictionary(c => c.GetProperty("id").GetString()!, c => c.GetProperty("online").GetInt64());
        Assert.Equal(1, credits[drivers[0].id]);
        Assert.Equal(0, credits[drivers[1].id]);
        Assert.True(await api.Scalar<bool>("SELECT EXISTS (SELECT 1 FROM player_skins k JOIN player_identities i USING (player_id) WHERE i.subject = @id AND k.skin_id = 5)", ("id", drivers[0].id)));
    }

    [Fact]
    public async Task Leaderboard_follows_board_order_and_pages_by_cursor()
    {
        for (int i = 0; i < 3; i++)
            await api.Authority().PostAsJsonAsync("/v1/authority/tournament-results",
                Results.Tournament(Drivers([40000 + i, 40000, 40000, 40000], [45000, 45000, 45000, 45000], [-1, 46000, 46000, 46000])));

        var all = new List<JsonElement>();
        string? cursor = null;
        do
        {
            var page = await api.Authority().GetFromJsonAsync<JsonElement>("/v1/leaderboard?limit=2" + (cursor is null ? "" : "&cursor=" + cursor));
            all.AddRange(page.GetProperty("items").EnumerateArray());
            cursor = page.GetProperty("nextCursor").ValueKind == JsonValueKind.Null ? null : page.GetProperty("nextCursor").GetString();
        } while (cursor != null);

        Assert.Equal(all.Count, all.Select(r => r.GetProperty("playerId").GetString()).Distinct().Count());
        for (int i = 1; i < all.Count; i++)
        {
            var a = all[i - 1]; var b = all[i];
            long pa = a.GetProperty("points").GetInt64(), pb = b.GetProperty("points").GetInt64();
            Assert.True(pa > pb || (pa == pb && a.GetProperty("wins").GetInt64() >= b.GetProperty("wins").GetInt64()));
            Assert.Equal(a.GetProperty("position").GetInt64() + 1, b.GetProperty("position").GetInt64());
        }
        // The calling authority sees its own account ids, as RankingRow.id.
        Assert.DoesNotContain(all, r => r.GetProperty("id").GetString()!.Contains('-'));
    }

    [Fact]
    public async Task Settings_accept_only_portable_values_with_versions()
    {
        var (client, _) = await api.NewPlayer("Prefs");
        var bad = await client.PatchAsJsonAsync("/v1/me/settings", new { settings = new { master = 0.5 }, version = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var ok = await (await client.PatchAsJsonAsync("/v1/me/settings", new { settings = new { bloom = false }, version = 1 })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, ok.GetProperty("version").GetInt64());
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await client.PatchAsJsonAsync("/v1/me/settings", new { settings = new { bloom = true }, version = 1 })).StatusCode);
    }

    [Fact]
    public async Task History_pages_newest_first()
    {
        var (client, _) = await api.NewPlayer("Pager");
        for (int i = 0; i < 5; i++)
            await client.PostAsJsonAsync("/v1/me/individual-results", new { raceId = ApiFixture.NewId(), track = i % 4, milliseconds = 50000 + i, completed = true, recordedUtc = DateTime.UtcNow.AddSeconds(i).ToString("O") });
        var first = await client.GetFromJsonAsync<JsonElement>("/v1/me/history?limit=3");
        var second = await client.GetFromJsonAsync<JsonElement>("/v1/me/history?limit=3&cursor=" + first.GetProperty("nextCursor").GetString());
        Assert.Equal(3, first.GetProperty("items").GetArrayLength());
        Assert.Equal(2, second.GetProperty("items").GetArrayLength());
        Assert.Equal(50004, first.GetProperty("items")[0].GetProperty("timeMs").GetInt32());
    }
}
