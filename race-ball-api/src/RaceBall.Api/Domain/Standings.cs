namespace RaceBall.Api.Domain;

/// <summary>
/// Server copy of Assets/_RaceBall/Scripts/Ranking/RaceStandings.cs. Orders by more valid rounds, lower sum of
/// valid times, more round wins and best single round; identical criteria share a place.
/// Keep both files in step; the end-to-end check submits results produced by the game itself.
/// </summary>
public static class Standings
{
    public readonly record struct Standing(int Index, int Place, int Total, int Wins, bool Completed);

    public static Standing[] Score(IReadOnlyList<int[]> times)
    {
        int rounds = times.Count == 0 ? 0 : times[0].Length;
        int[] lowest = Enumerable.Range(0, rounds).Select(round =>
            times.Where(t => t[round] >= 0).Select(t => t[round]).DefaultIfEmpty(int.MaxValue).Min()).ToArray();

        var ordered = times.Select((row, index) =>
        {
            int valid = row.Count(time => time >= 0);
            int total = row.Where(time => time >= 0).Sum();
            int wins = row.Where((time, i) => time >= 0 && time == lowest[i]).Count();
            int best = row.Where(time => time >= 0).DefaultIfEmpty(int.MaxValue).Min();
            return (index, valid, total, wins, best);
        }).OrderByDescending(x => x.valid).ThenBy(x => x.total).ThenByDescending(x => x.wins).ThenBy(x => x.best).ToArray();

        var results = new List<Standing>();
        for (int i = 0; i < ordered.Length; i++)
        {
            var item = ordered[i];
            bool tied = i > 0 && item.valid == ordered[i - 1].valid && item.total == ordered[i - 1].total
                && item.wins == ordered[i - 1].wins && item.best == ordered[i - 1].best;
            results.Add(new Standing(item.index, tied ? results[i - 1].Place : i + 1, item.total, item.wins, item.valid == rounds));
        }
        return results.ToArray();
    }

    public static int Points(int place) => place switch { 1 => 100, 2 => 60, 3 => 30, _ => 0 };
}
