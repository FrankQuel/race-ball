using RaceBall.Api.Domain;

namespace RaceBall.Api.Tests;

/// <summary>Builds official results the same way OfficialResult.Capture does in the game.</summary>
public static class Results
{
    public static OfficialResultDto Tournament(params (string id, string name, int[] splits)[] drivers) =>
        Build(true, 3, drivers);

    public static OfficialResultDto Race(int track, params (string id, string name, int[] splits)[] drivers) =>
        Build(false, track, drivers);

    private static OfficialResultDto Build(bool ranked, int track, (string id, string name, int[] splits)[] drivers)
    {
        var scored = Standings.Score(drivers.Select(d => d.splits).ToArray());
        return new OfficialResultDto
        {
            Id = (ranked ? "rank/" : "online/") + ApiFixture.NewId(),
            SessionId = ApiFixture.NewId(),
            Track = track,
            Ranked = ranked,
            Validated = true,
            RecordedUtc = DateTime.UtcNow.ToString("O"),
            Drivers = scored.Select(s => new OfficialDriverDto
            {
                Id = drivers[s.Index].id,
                Name = drivers[s.Index].name,
                Skin = 0,
                Place = s.Completed ? s.Place : 0,
                TotalMilliseconds = s.Completed ? s.Total : -1,
                Points = ranked && s.Completed ? Standings.Points(s.Place) : 0,
                Splits = drivers[s.Index].splits,
                Completed = s.Completed
            }).ToArray()
        };
    }
}
