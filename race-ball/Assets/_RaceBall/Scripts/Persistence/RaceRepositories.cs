using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using RaceBall.StageTwo;
using UnityEngine;

namespace RaceBall.StageThree
{
    internal interface IPlayerProfileRepository
    {
        RaceSave.PlayerData Load(Func<RaceSave.PlayerData, RaceSave.PlayerData> validate);
        Task SaveAsync(RaceSave.PlayerData profile);
        void Flush();
    }

    internal interface ICompetitiveRepository
    {
        RankingRow Authenticate(string token, string name, out string issued);
        RankingRow Find(string id);
        RankingRow[] Board();
        void Commit(OfficialResult result, bool includeBots);
    }

    [Serializable]
    internal sealed class OfficialResult
    {
        [Serializable]
        public sealed class Driver
        {
            public string id, name;
            public int skin, place, totalMilliseconds, points;
            public int[] splits;
            public bool completed, bot;
        }

        public string id, sessionId;
        public int track;
        public bool ranked, validated;
        public string recordedUtc;
        public Driver[] drivers;

        public static OfficialResult Capture(RaceRoom room) => new()
        {
            id = (room.ranked ? "rank/" : "online/") + room.id,
            sessionId = room.sessionId,
            track = room.track,
            ranked = room.ranked,
            validated = true,
            recordedUtc = DateTime.UtcNow.ToString("O"),
            drivers = RaceStandings.Score(room, room.ranked).Select(row => new Driver
            {
                id = row.member.id, name = row.member.name, skin = row.member.skin, place = row.completed ? row.place : 0,
                totalMilliseconds = row.completed ? row.total : -1,
                points = room.ranked && row.completed ? RaceStandings.Points(row.place) : 0,
                splits = row.member.times.Take(room.heat + 1).ToArray(),
                completed = row.completed, bot = row.member.bot
            }).ToArray()
        };
    }

    internal static class RaceRepositories
    {
        /// <summary>RACE_BALL_STORAGE: empty or "local" (JSON files) or "remote" (JSON plus the Race Ball data API).
        /// It stays independent from RACE_BALL_ENV; use a separate API and database for each environment.</summary>
        internal static bool Remote
        {
            get
            {
                string provider = RaceEnvironment.Read("RACE_BALL_STORAGE");
                if (provider.Length == 0 || string.Equals(provider, "local", StringComparison.OrdinalIgnoreCase)) return false;
                if (string.Equals(provider, "remote", StringComparison.OrdinalIgnoreCase)) return true;
                throw new IOException("RACE_BALL_STORAGE accepts local or remote. The configured provider is unavailable.");
            }
        }

        internal static IPlayerProfileRepository Profile(string path)
        {
            var local = new LocalProfileRepository(path);
            return Remote ? new RemoteProfileRepository(local, RemoteApi.FromEnvironment(), path) : local;
        }

        /// <summary>The dedicated authority mirrors official results to the API. The DEVELOPMENT simulator keeps its
        /// bot practice local, because bot and simulator results never enter the central ranking.</summary>
        internal static ICompetitiveRepository Competition(string path, bool dedicated = false)
        {
            var local = new AuthorityStore(path);
            if (!Remote || !dedicated) return local;
            string token = RaceEnvironment.Read("RACE_BALL_API_TOKEN");
            if (!RemoteApi.ValidToken(token))
                throw new IOException("RACE_BALL_STORAGE=remote on the server needs RACE_BALL_API_TOKEN (64 hexadecimal characters).");
            return new RemoteCompetitiveRepository(local, RemoteApi.FromEnvironment(), token,
                Path.Combine(Path.GetDirectoryName(path) ?? "", "raceball-authority-outbox.json"));
        }
    }

    internal sealed class LocalProfileRepository : IPlayerProfileRepository
    {
        private readonly string path;
        private readonly object sync = new();
        private Task writes = Task.CompletedTask;

        public LocalProfileRepository(string path) => this.path = path;

        public RaceSave.PlayerData Load(Func<RaceSave.PlayerData, RaceSave.PlayerData> validate) =>
            Read(path, validate) ?? Read(path + ".bak", validate) ?? new RaceSave.PlayerData();

        private static RaceSave.PlayerData Read(string path, Func<RaceSave.PlayerData, RaceSave.PlayerData> validate)
        {
            try { return validate(AtomicJson.Read<RaceSave.PlayerData>(path)); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
            {
                Debug.LogWarning("Race Ball could not read the local profile: " + error.Message);
                return null;
            }
        }

        public Task SaveAsync(RaceSave.PlayerData profile)
        {
            string json = JsonUtility.ToJson(profile, true);
            lock (sync)
                return writes = writes.ContinueWith(_ => AtomicJson.Write(path, json), TaskScheduler.Default);
        }

        public void Flush()
        {
            Task pending;
            lock (sync) pending = writes;
            try { pending.GetAwaiter().GetResult(); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogWarning("Race Ball could not save the local profile: " + error.Message);
            }
        }
    }

    internal static class AtomicJson
    {
        internal static T Read<T>(string path) where T : class =>
            File.Exists(path) ? JsonUtility.FromJson<T>(File.ReadAllText(path)) : null;

        internal static void Write(string path, string json)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string pending = path + ".tmp";
            File.WriteAllText(pending, json);
            if (File.Exists(path)) File.Replace(pending, path, path + ".bak");
            else File.Move(pending, path);
        }
    }
}
