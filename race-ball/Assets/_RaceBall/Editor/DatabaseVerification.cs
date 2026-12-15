using System;
using System.IO;
using System.Linq;
using System.Threading;
using RaceBall.StageTwo;
using UnityEngine;

namespace RaceBall.StageThree.Editor
{
    /// <summary>
    /// End-to-end check of RACE_BALL_STORAGE=remote against a running race-ball-api (DEVELOPMENT database).
    /// Batch mode: -executeMethod RaceBall.StageThree.Editor.DatabaseVerification.Run with RACE_BALL_STORAGE=remote,
    /// RACE_BALL_API_URL and RACE_BALL_API_TOKEN in the environment. Results are produced by the game's own
    /// OfficialResult.Capture, so the API's copy of the standings rules is checked against the real ones.
    /// </summary>
    internal static class DatabaseVerification
    {
        [Serializable] private sealed class BoardPage { public RankingRow[] items; }
        [Serializable] private sealed class TrackProgress { public int track; public long attempts, finished; public int bestMs; }
        [Serializable] private sealed class Progress { public TrackProgress[] tracks; public int[] ownedSkins; }

        public static void Run()
        {
            Check(RaceRepositories.Remote, "RACE_BALL_STORAGE is remote");
            var api = RemoteApi.FromEnvironment();
            string token = RaceEnvironment.Read("RACE_BALL_API_TOKEN");
            string folder = Path.Combine(Path.GetTempPath(), "RaceBall-DatabaseCheck-" + Guid.NewGuid().ToString("N"));

            // 1. Authority: accounts, a tournament and a private race reach PostgreSQL through the outbox.
            var store = (RemoteCompetitiveRepository)RaceRepositories.Competition(Path.Combine(folder, "a", "raceball-authority.json"), dedicated: true);
            string[] ids = new[] { "Vega", "Vector", "Apex" }.Select(name => store.Authenticate("", name, out _).id).ToArray();
            RaceRoom tournament = Room(true, 3, ids, new[] { 60000, 61000, 62000, 63000 }, new[] { 61000, 60000, 64000, 65000 }, new[] { 70000, -1, 70000, 70000 });
            store.Commit(OfficialResult.Capture(tournament), false);
            store.Commit(OfficialResult.Capture(tournament), false);   // local journal and outbox both deduplicate
            store.Commit(OfficialResult.Capture(Room(false, 1, ids.Take(2).ToArray(), new[] { 45000 }, new[] { 47000 })), false);
            Check(Drain(store), "authority outbox delivers accounts, tournament and private race");
            Check(store.Rejected == 0, "the API accepts results captured by the game (standings rules agree)");

            RankingRow[] board = Board(api, token);
            foreach (string id in ids)
            {
                RankingRow remote = board.FirstOrDefault(row => row.id == id), mine = store.Find(id);
                Check(remote != null && remote.points == mine.points && remote.wins == mine.wins && remote.completed == mine.completed
                    && remote.tournaments == mine.tournaments && remote.online == mine.online && remote.best == mine.best,
                    "central ranking matches the authority journal for " + mine.name);
            }
            Check(store.Find(ids[0]).points == 100 && store.Find(ids[1]).points == 60 && store.Find(ids[2]).points == 0,
                "100 / 60 points and DNF with zero points");

            // 2. Migration: an existing local authority file is imported once when remote storage is enabled.
            string legacyPath = Path.Combine(folder, "b", "raceball-authority.json");
            var legacy = new AuthorityStore(legacyPath);
            string[] old = new[] { "Nova", "Orbit", "Comet" }.Select(name => legacy.Authenticate("", name, out _).id).ToArray();
            legacy.Commit(OfficialResult.Capture(Room(true, 3, old, new[] { 50000, 50000, 50000, 50000 }, new[] { 50000, 50000, 50000, 50000 }, new[] { 52000, 52000, 52000, 52000 })), false);
            var migrated = (RemoteCompetitiveRepository)RaceRepositories.Competition(legacyPath, dedicated: true);
            Check(Drain(migrated) && migrated.Rejected == 0, "existing authority accounts and history migrate once");
            board = Board(api, token);
            Check(old.Take(2).All(id => board.Any(row => row.id == id && row.points == 100)), "tied migrated winners share place and points");
            var reopened = (RemoteCompetitiveRepository)RaceRepositories.Competition(legacyPath, dedicated: true);
            Check(reopened.Pending == 0, "reopening does not queue the migration again");

            // 3. Player profile: local first, then mirrored with a device identity and personal results.
            string profilePath = Path.Combine(folder, "c", "raceball-profile-v1.json");
            var profiles = (RemoteProfileRepository)RaceRepositories.Profile(profilePath);
            RaceSave.PlayerData data = profiles.Load(value => value);
            data.id = Guid.NewGuid().ToString("N");
            data.name = "DB Check";
            data.description = "remote sync";
            string raceId = Guid.NewGuid().ToString("N");
            data.individualResults.Add(new RaceSave.IndividualRaceResult
            { raceId = raceId, playerId = data.id, track = 2, milliseconds = 73456, completed = true, recordedUtc = DateTime.UtcNow.ToString("O") });
            profiles.SaveAsync(data).GetAwaiter().GetResult();
            Check(profiles.WaitIdle(TimeSpan.FromSeconds(30)), "profile snapshot is mirrored");
            var sync = profiles.State;
            Check(sync.playerId.Length > 0 && sync.synced.Contains(raceId) && sync.name == "DB Check" && sync.lastError.Length == 0,
                "remote player created with name, description and personal result");

            data.name = "DB Check 2";
            profiles.SaveAsync(data).GetAwaiter().GetResult();
            Check(profiles.WaitIdle(TimeSpan.FromSeconds(30)) && profiles.State.name == "DB Check 2" && profiles.State.playerId == sync.playerId,
                "renaming keeps the remote identity");

            string device = File.ReadAllText(profilePath + ".remote.key").Trim();
            var progress = JsonUtility.FromJson<Progress>(api.Send("GET", "v1/me/progress", null, device, CancellationToken.None).GetAwaiter().GetResult().body);
            Check(progress.tracks[2].bestMs == 73456 && progress.tracks[2].finished == 1 && progress.ownedSkins.Contains(3),
                "personal best and track skin are stored remotely");
            profiles.Flush();

            Directory.Delete(folder, true);
            Debug.Log("RACEBALL DATABASE VERIFICATION PASSED");
        }

        private static RaceRoom Room(bool ranked, int track, string[] ids, params int[][] times)
        {
            return new RaceRoom
            {
                id = Guid.NewGuid().ToString("N"), sessionId = Guid.NewGuid().ToString("N"), ranked = ranked,
                track = track, heat = ranked ? 3 : 0, phase = SessionPhase.Results,
                players = ids.Select((id, i) => new RaceMember
                {
                    id = id, name = new[] { "Vega", "Vector", "Apex" }[i], slot = i, skin = 0,
                    times = ranked ? times[i] : new[] { times[i][0], -2, -2, -2 }
                }).ToArray()
            };
        }

        private static bool Drain(RemoteCompetitiveRepository store)
        {
            DateTime limit = DateTime.UtcNow.AddSeconds(45);
            while (store.Pending > 0 && DateTime.UtcNow < limit) Thread.Sleep(100);
            return store.Pending == 0;
        }

        private static RankingRow[] Board(RemoteApi api, string token)
        {
            var response = api.Send("GET", "v1/leaderboard?limit=100", null, token, CancellationToken.None).GetAwaiter().GetResult();
            Check(response.Ok, "leaderboard responds");
            return JsonUtility.FromJson<BoardPage>(response.body).items;
        }

        private static void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("Database verification failed: " + description);
            Debug.Log("PASS: " + description);
        }
    }
}
