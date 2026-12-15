using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RaceBall.Api.Domain;

public static partial class ResultValidator
{
    [GeneratedRegex("^[0-9a-f]{32}$")] private static partial Regex HexId();
    // Same character set as RaceSave.SetProfile and OnlineGame.SafeName (Unicode letters and digits).
    [GeneratedRegex("^[\\p{L}\\p{N} _.\\-]{1,20}$")] private static partial Regex DriverName();
    [GeneratedRegex("^[A-Za-z0-9_\\-]{1,64}$")] private static partial Regex AccountId();

    /// <summary>Returns null when the official result is consistent with the game rules, otherwise the reason.</summary>
    public static string? Check(OfficialResultDto r, bool expectRanked)
    {
        if (r.Ranked != expectRanked) return expectRanked ? "Tournament results must be ranked." : "Race results must not be ranked.";
        string prefix = expectRanked ? "rank/" : "online/";
        if (!r.Id.StartsWith(prefix, StringComparison.Ordinal) || !HexId().IsMatch(r.Id[prefix.Length..]))
            return "The result id must be " + prefix + "<32 hex digits>.";
        if (!HexId().IsMatch(r.SessionId)) return "The session id must be 32 hex digits.";
        if (!r.Validated) return "Only validated results are accepted.";
        if (!DateTimeOffset.TryParse(r.RecordedUtc, out _)) return "recordedUtc must be an ISO-8601 time.";
        if (r.Track is < 0 or > 3) return "Unknown track.";
        if (r.Drivers is null || r.Drivers.Length is < 2 or > 3) return "A race has two or three drivers.";
        if (expectRanked && r.Drivers.Length != 3) return "A tournament has exactly three drivers.";
        if (expectRanked && r.Track != 3) return "A tournament closes on Cosmic Circuit, track 3.";
        if (r.Drivers.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count() != r.Drivers.Length) return "Duplicate driver.";

        int rounds = expectRanked ? 4 : 1;
        foreach (var d in r.Drivers)
        {
            if (d.Bot) return "Bot and simulator results are not accepted.";
            if (!AccountId().IsMatch(d.Id ?? "")) return "Invalid driver id.";
            if (!DriverName().IsMatch(d.Name ?? "")) return "Invalid driver name.";
            if (d.Skin is < 0 or > 8) return "Invalid skin.";
            if (d.Splits is null || d.Splits.Length != rounds) return $"Each driver needs {rounds} round time(s).";
            if (d.Splits.Any(t => t == 0 || t < -1)) return "Round times are positive milliseconds or -1 for DNF.";
        }

        var scored = Standings.Score(r.Drivers.Select(d => d.Splits).ToArray());
        foreach (var s in scored)
        {
            var d = r.Drivers[s.Index];
            int place = s.Completed ? s.Place : 0;
            int total = s.Completed ? s.Total : -1;
            int points = expectRanked && s.Completed ? Standings.Points(s.Place) : 0;
            if (d.Completed != s.Completed || d.Place != place || d.TotalMilliseconds != total || d.Points != points)
                return $"Standings for driver {d.Id} do not match the race rules.";
        }
        return null;
    }

    /// <summary>SHA-256 of a canonical JSON form: drivers ordered by id, fixed property order.</summary>
    public static byte[] CanonicalHash(OfficialResultDto r)
    {
        var canonical = new
        {
            r.Id, r.SessionId, r.Track, r.Ranked, r.Validated, r.RecordedUtc,
            Drivers = r.Drivers.OrderBy(d => d.Id, StringComparer.Ordinal).Select(d => new
            {
                d.Id, d.Name, d.Skin, d.Place, d.TotalMilliseconds, d.Points, d.Splits, d.Completed, d.Bot
            })
        };
        return SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(canonical)));
    }

    public static bool ValidAccountId(string id) => AccountId().IsMatch(id ?? "");
    public static bool ValidName(string name) => DriverName().IsMatch(name ?? "");
    public static bool ValidAlias(string alias) => HexId().IsMatch(alias ?? "");
}
