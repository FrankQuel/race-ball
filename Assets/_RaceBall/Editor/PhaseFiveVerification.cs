using System;
using System.Linq;
using System.IO;
using RaceBall.StageTwo;
using UnityEngine;

namespace RaceBall.StageThree.Editor
{
    internal static class PhaseFiveVerification
    {
        public static void CheckAuthority()
        {
            var art = RaceCatalog.Current;
            Check(art.menuMusic != null && art.lobbyMusic != null && art.resultsMusic != null && art.awardsMusic != null
                && art.tracks.All(track => track.music != null) && art.tracks.Select(track => track.music).Distinct().Count() == 4,
                "all eight soundtrack cues are assigned");
            Check(art.mixer != null && new[] { "Master", "Music", "SFX", "UI", "Ambience" }.All(channel =>
                art.mixer.FindMatchingGroups(channel).Length > 0) && art.mixer.FindSnapshot("Paused") != null,
                "audio mixer groups and pause snapshot are present");

            string folder = Path.Combine(Path.GetTempPath(), "RaceBall5-ProfileCheck-" + Guid.NewGuid().ToString("N"));
            var profile = RaceRepositories.Profile(Path.Combine(folder, "profile.json"));
            var driverProfile = new RaceSave.PlayerData
            {
                id = "local-pilot", attempts = 2, races = 1, equipped = 1, completed = 1,
                individualResults = new()
                {
                    new RaceSave.IndividualRaceResult { raceId = "single-1", playerId = "local-pilot", track = 0, milliseconds = 5030, completed = true },
                    new RaceSave.IndividualRaceResult { raceId = "single-2", playerId = "local-pilot", track = 0, milliseconds = 343, completed = false }
                }
            };
            profile.SaveAsync(driverProfile).GetAwaiter().GetResult();
            var loaded = profile.Load(value => value);
            Check(loaded.id == driverProfile.id && loaded.attempts == 2 && loaded.equipped == 1
                && loaded.individualResults.Count == 2 && !loaded.individualResults[1].completed,
                "local repository restores independent solo results, equipment and attempts");

            double now = 0;
            var authority = new RaceAuthority(() => now, 100, 15, 8);
            authority.Join("a", "Alpha", 0, "create", "");
            string code = authority.Room.code;
            authority.Join("b", "Beta", 4, "join", code);
            authority.Command("a", new SessionMessage { type = "track", value = 2 });
            foreach (var driver in authority.Room.players)
                authority.Command(driver.id, new SessionMessage { type = "ready", ready = true });
            authority.Command("a", new SessionMessage { type = "start" });

            void Launch()
            {
                authority.AuthorityLoaded();
                foreach (var driver in authority.Room.players)
                    authority.Command(driver.id, new SessionMessage { type = "loaded", id = authority.Room.RaceId });
                authority.Tick();
                now = authority.Room.startsAt + 2;
            }

            void Vote(string driver, bool yes, string id) =>
                authority.Command(driver, new SessionMessage { type = "vote", id = id, ready = yes });

            Launch();
            string first = authority.Room.id;
            var alpha = authority.Room.players[0];
            authority.Finish(alpha);
            int screenTime = alpha.times[0];
            authority.Command(alpha.id, new SessionMessage { type = "drive", id = authority.Room.RaceId, sequence = 1, x = 1 });
            now += 5;
            authority.Tick();
            Check(authority.Room.phase == SessionPhase.Racing && authority.Room.players[1].times[0] == -2
                && alpha.times[0] == screenTime && authority.Input(alpha.id).direction == Vector2.zero,
                "finisher keeps official time, cannot drive, other driver remains active");
            now = authority.Room.closesAt + .01;
            authority.Tick();
            Check(authority.Room.phase == SessionPhase.Results && authority.Room.players[1].times[0] == -1,
                "grace expiration settles unfinished driver before official results");
            now = authority.Room.phaseEndsAt + .01;
            authority.Tick();
            Vote("a", true, first);
            Vote("b", true, "previous-race");
            Check(authority.Room.phase == SessionPhase.Vote, "one yes and stale vote cannot start a rematch");
            Vote("b", true, first);
            Check(authority.Room.phase == SessionPhase.Loading && authority.Room.id != first &&
                authority.Room.code == code && authority.Room.track == 2 && authority.Room.players[1].skin == 4
                && authority.Room.players.All(p => p.times[0] == -2),
                "unanimous rematch resets results and preserves lobby code, track and skins");

            Launch();
            foreach (var driver in authority.Room.players) authority.Finish(driver);
            authority.Tick();
            now = authority.Room.phaseEndsAt + .01;
            authority.Tick();
            Vote("a", false, authority.Room.id);
            now += 1.1;
            authority.Tick();
            Check(authority.Room.phase == SessionPhase.Lobby && authority.Room.code == code &&
                authority.Room.players.All(p => !p.ready), "a no vote returns the same room to its lobby");
        }

        private static void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("Phase 5 verification failed: " + description);
            Debug.Log("PASS: " + description);
        }
    }
}
