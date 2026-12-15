using System;
using RaceBall.StageThree;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RaceBall.StageTwo
{
    public static class RaceSave
    {
        [Serializable]
        public sealed class Preferences
        {
            public float master = .76f, music = .58f, effects = .80f, ui = .69f;
            public bool mute, bloom = true, motionBlur;
            public int width, height, displayMode = -1, quality = -1, sync = 1, frameRate = 120, shadows = 2, antialiasing = 1;
            public string[] keys = new string[7];
        }

        [Serializable]
        public sealed class IndividualRaceResult
        {
            public string raceId, playerId, recordedUtc;
            public string mode = "single";
            public int track, milliseconds;
            public bool completed;
        }

        [Serializable]
        public sealed class PlayerData
        {
            public int version = 1;
            public string id = "", name = "", description = "", createdUtc = "";
            public int equipped, completed, races, onlineEntries, rankingEntries, rankingWins;
            public int[] best = new int[4];
            public int attempts;
            public List<IndividualRaceResult> individualResults = new();
            public List<string> creditedResults = new();
            public Preferences settings = new();
        }

        public readonly struct Result
        {
            public readonly int best;
            public readonly bool personalBest, unlocked;
            public Result(int best, bool personalBest, bool unlocked)
            {
                this.best = best;
                this.personalBest = personalBest;
                this.unlocked = unlocked;
            }
        }

        private static PlayerData data;
        private static IPlayerProfileRepository repository;
        private static bool loggedProviderFailure, quitting;
        private static string SavePath => Path.Combine(Application.persistentDataPath, RaceEnvironment.Production ? "raceball-profile-v1.json" : "raceball-development-v1.json");
        public static PlayerData Data => data ??= LoadProfile();

        private static PlayerData LoadProfile()
        {
            try
            {
                repository ??= RaceRepositories.Profile(SavePath);
                return repository.Load(Validate);
            }
            catch (IOException error)
            {
                ReportStorage(error);
                return new PlayerData();
            }
        }

        private static void ReportStorage(Exception error)
        {
            if (loggedProviderFailure) return;
            loggedProviderFailure = true;
            Debug.LogWarning(error.Message);
        }
        public static string DisplayName => string.IsNullOrEmpty(Data.name) ? "DRIVER" : Data.name;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            repository?.Flush();
            repository = null;
            data = null;
            loggedProviderFailure = quitting = false;
            Application.quitting -= OnQuit;
            Application.quitting += OnQuit;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged -= OnEditorPlayMode;
            UnityEditor.EditorApplication.playModeStateChanged += OnEditorPlayMode;
#endif
        }

        private static void OnQuit()
        {
            quitting = true;
            repository?.Flush();
        }

#if UNITY_EDITOR
        private static void OnEditorPlayMode(UnityEditor.PlayModeStateChange state)
        {
            if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode) OnQuit();
        }
#endif

        private static PlayerData Validate(PlayerData loaded)
        {
            if (loaded is null || loaded.version != 1) return null;
            loaded.id = Guid.TryParse(loaded.id, out _) ? loaded.id : "";
            loaded.name = (loaded.name ?? "").Trim();
            if (loaded.name.Length > 20) loaded.name = loaded.name[..20];
            loaded.description ??= "";
            if (loaded.description.Length > 120) loaded.description = loaded.description[..120];
            loaded.best ??= new int[4];
            Array.Resize(ref loaded.best, 4);
            for (int i = 0; i < loaded.best.Length; i++) loaded.best[i] = Math.Max(0, loaded.best[i]);
            loaded.settings ??= new Preferences();
            Array.Resize(ref loaded.settings.keys, 7);
            loaded.settings.master = Mathf.Clamp01(loaded.settings.master);
            loaded.settings.music = Mathf.Clamp01(loaded.settings.music);
            loaded.settings.effects = Mathf.Clamp01(loaded.settings.effects);
            loaded.settings.ui = Mathf.Clamp01(loaded.settings.ui);
            loaded.completed &= 15;
            loaded.races = Mathf.Max(0, loaded.races);
            loaded.attempts = Mathf.Max(loaded.attempts, loaded.races);
            loaded.individualResults ??= new List<IndividualRaceResult>();
            loaded.onlineEntries = Mathf.Max(0, loaded.onlineEntries);
            loaded.rankingEntries = Mathf.Max(0, loaded.rankingEntries);
            loaded.rankingWins = Mathf.Max(0, loaded.rankingWins);
            loaded.creditedResults ??= new List<string>();
            if (!IsUnlocked(loaded, loaded.equipped)) loaded.equipped = 0;
            return loaded;
        }

        public static async void Save()
        {
            try
            {
                PlayerData profile = Data;
                repository ??= RaceRepositories.Profile(SavePath);
                var write = repository.SaveAsync(profile);
                if (quitting) repository.Flush();
                else await write;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                ReportStorage(error);
            }
        }

        public static bool SetProfile(string rawName, string description, out string message)
        {
            string name = (rawName ?? "").Trim();
            if (name.Length == 0 || name.Length > 20)
            {
                message = "Enter a name between 1 and 20 characters.";
                return false;
            }
            foreach (char character in name)
            {
                if (char.IsLetterOrDigit(character) || character is ' ' or '_' or '-' or '.') continue;
                message = "Use letters, numbers, spaces, periods, dashes or underscores.";
                return false;
            }

            EnsureIdentity();
            Data.name = name;
            description = (description ?? "").Trim();
            Data.description = description.Length <= 120 ? description : description[..120];
            Save();
            message = "";
            return true;
        }

        public static bool IsUnlocked(int skin) => IsUnlocked(Data, skin);
        private static bool IsUnlocked(PlayerData profile, int skin) => skin switch
        {
            0 => true,
            >= 1 and <= 4 => (profile.completed & (1 << (skin - 1))) != 0,
            5 => profile.onlineEntries > 0,
            6 => profile.rankingEntries > 0,
            7 => profile.rankingWins >= 1,
            8 => profile.rankingWins >= 3,
            _ => false
        };

        public static int UnlockedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i <= 8; i++) if (IsUnlocked(i)) count++;
                return count;
            }
        }

        public static int CompletedCount
        {
            get
            {
                int count = 0;
                for (int i = 1; i <= 4; i++) if (IsUnlocked(i)) count++;
                return count;
            }
        }

        public static bool Equip(int skin)
        {
            if (!IsUnlocked(skin)) return false;
            Data.equipped = skin;
            Save();
            return true;
        }

        public static Result CompleteTrack(int track, int milliseconds, string raceId = null)
        {
            if (track < 0 || track >= 4 || milliseconds <= 0) return default;
            if (!AddIndividualResult(raceId ?? Guid.NewGuid().ToString("N"), track, milliseconds, true))
                return new Result(Data.best[track], false, false);
            bool first = (Data.completed & (1 << track)) == 0;
            bool best = Data.best[track] == 0 || milliseconds < Data.best[track];
            Data.completed |= 1 << track;
            Data.races++;
            if (best) Data.best[track] = milliseconds;
            Save();
            return new Result(Data.best[track], best, first);
        }

        public static void RecordAbandoned(string raceId, int track, int milliseconds)
        {
            if (track is < 0 or > 3 || string.IsNullOrEmpty(raceId)) return;
            if (AddIndividualResult(raceId, track, milliseconds, false)) Save();
        }

        private static bool AddIndividualResult(string raceId, int track, int milliseconds, bool completed)
        {
            if (Data.individualResults.Exists(result => result.raceId == raceId)) return false;
            EnsureIdentity();
            Data.attempts++;
            Data.individualResults.Add(new IndividualRaceResult
            {
                raceId = raceId, playerId = Data.id, track = track, milliseconds = milliseconds,
                completed = completed, recordedUtc = DateTime.UtcNow.ToString("O")
            });
            return true;
        }

        private static void EnsureIdentity()
        {
            if (!string.IsNullOrEmpty(Data.id)) return;
            Data.id = Guid.NewGuid().ToString("N");
            Data.createdUtc = DateTime.UtcNow.ToString("O");
        }

        // Copy progress only from the authenticated race authority.
        public static void ApplyAuthorityProgress(int online, int ranking, int wins)
        {
            if (Data.onlineEntries == online && Data.rankingEntries == ranking && Data.rankingWins == wins) return;
            Data.onlineEntries = Math.Max(0, online);
            Data.rankingEntries = Math.Max(0, ranking);
            Data.rankingWins = Math.Max(0, wins);
            if (!IsUnlocked(Data.equipped)) Data.equipped = 0;
            Save();
        }

        public static void RecordVerifiedOnlineParticipation(string resultId)
        {
            if (!Credit("online/", resultId)) return;
            Data.onlineEntries++;
            Save();
        }

        public static void RecordVerifiedRankingResult(string resultId, int place)
        {
            if (place < 1 || !Credit("ranking/", resultId)) return;
            Data.rankingEntries++;
            if (place == 1) Data.rankingWins++;
            Save();
        }

        private static bool Credit(string category, string resultId)
        {
            if (string.IsNullOrWhiteSpace(resultId)) return false;
            string key = category + resultId;
            if (Data.creditedResults.Contains(key)) return false;
            Data.creditedResults.Add(key);
            return true;
        }
    }
}

