using System.Collections.Generic;
using System.Linq;

namespace RaceBall.StageThree
{
    public static class RaceStandings
    {
        public readonly struct Standing
        {
            public readonly RaceMember member;
            public readonly int place, total, wins;
            public readonly bool completed;
            public Standing(RaceMember member, int place, int total, int wins, bool completed)
            { this.member = member; this.place = place; this.total = total; this.wins = wins; this.completed = completed; }
        }

        public static Standing[] Score(RaceRoom room, bool aggregate)
        {
            int first = aggregate && room.ranked ? 0 : room.heat;
            int rounds = room.heat - first + 1;
            int[] lowest = Enumerable.Range(first, rounds).Select(index =>
                room.players.Where(p => p.times[index] >= 0).Select(p => p.times[index]).DefaultIfEmpty(int.MaxValue).Min()).ToArray();

            var ordered = room.players.Select(member =>
            {
                int[] times = member.times.Skip(first).Take(rounds).ToArray();
                int valid = times.Count(time => time >= 0);
                int total = times.Where(time => time >= 0).Sum();
                int wins = times.Where((time, i) => time >= 0 && time == lowest[i]).Count();
                int best = times.Where(time => time >= 0).DefaultIfEmpty(int.MaxValue).Min();
                return (member, valid, total, wins, best);
            }).OrderByDescending(x => x.valid).ThenBy(x => x.total).ThenByDescending(x => x.wins).ThenBy(x => x.best).ToArray();
            var results = new List<Standing>();
            for (int i = 0; i < ordered.Length; i++)
            {
                var item = ordered[i];
                bool tied = i > 0 && item.valid == ordered[i - 1].valid && item.total == ordered[i - 1].total
                    && item.wins == ordered[i - 1].wins && item.best == ordered[i - 1].best;
                results.Add(new Standing(item.member, tied ? results[i - 1].place : i + 1, item.total, item.wins, item.valid == rounds));
            }
            return results.ToArray();
        }

        public static int Points(int place) => place switch { 1 => 100, 2 => 60, 3 => 30, _ => 0 };
    }
}
