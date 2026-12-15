using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RaceBall.StageTwo;
using UnityEngine;

namespace RaceBall.StageThree
{
    /// <summary>
    /// Player profile when RACE_BALL_STORAGE=remote. The local JSON v1 is still loaded and saved first, so Single
    /// Player works offline. A worker thread then mirrors name, description, equipped skin 0–4 and personal results
    /// to the API with stable ids, and merges remote personal bests back on the main thread.
    /// Identity: a device token in "&lt;profile&gt;.remote.key" (subject of issuer raceball-device). The local GUID is only
    /// sent as an alias.
    /// </summary>
    internal sealed class RemoteProfileRepository : IPlayerProfileRepository
    {
        [Serializable]
        internal sealed class SyncState
        {
            public string playerId = "", name = "", description = "";
            public long version;
            public int equipped = -1;
            public List<string> synced = new();
            public string lastError = "";
        }

        [Serializable] private sealed class CreateRequest { public string token, displayName, description, localAlias; }
        [Serializable] private sealed class Patch { public string displayName, description; }
        [Serializable] private sealed class Equip { public int skinId; public long version; }
        [Serializable] private sealed class Profile { public string playerId, displayName, description; public int equippedSkinId; public long version; }
        [Serializable] private sealed class Individual { public string raceId, recordedUtc; public int track, milliseconds; public bool completed; }
        [Serializable] private sealed class TrackProgress { public int track; public long finished; public int bestMs; }
        [Serializable] private sealed class Progress { public TrackProgress[] tracks; }

        private readonly LocalProfileRepository local;
        private readonly RemoteApi api;
        private readonly string statePath, tokenPath;
        private readonly SynchronizationContext mainThread = SynchronizationContext.Current;
        private readonly SemaphoreSlim wake = new(0);
        private readonly CancellationTokenSource stop = new();
        private readonly object sync = new();
        private SyncState state;
        private string snapshot;
        private RaceSave.PlayerData current;
        private Task worker = Task.CompletedTask;

        internal RemoteProfileRepository(LocalProfileRepository local, RemoteApi api, string profilePath)
        {
            this.local = local;
            this.api = api;
            statePath = profilePath + ".remote.json";
            tokenPath = profilePath + ".remote.key";
        }

        internal SyncState State { get { lock (sync) return state; } }

        public RaceSave.PlayerData Load(Func<RaceSave.PlayerData, RaceSave.PlayerData> validate)
        {
            current = local.Load(validate);
            Queue(current);
            return current;
        }

        public Task SaveAsync(RaceSave.PlayerData profile)
        {
            current = profile;
            Task write = local.SaveAsync(profile);
            Queue(profile);
            return write;
        }

        public void Flush()
        {
            local.Flush();
            stop.Cancel();
        }

        /// <summary>Serialized on the calling (main) thread; the worker only reads this immutable copy.</summary>
        private void Queue(RaceSave.PlayerData profile)
        {
            lock (sync)
            {
                snapshot = JsonUtility.ToJson(profile);
                if (worker.IsCompleted && !stop.IsCancellationRequested) worker = Task.Run(() => Run(stop.Token));
            }
            wake.Release();
        }

        /// <summary>Lets a check wait until the latest snapshot has been mirrored (or failed).</summary>
        internal bool WaitIdle(TimeSpan timeout)
        {
            DateTime limit = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < limit)
            {
                lock (sync) if (snapshot == null && idle) return true;
                Thread.Sleep(50);
            }
            return false;
        }

        private bool idle;

        private async Task Run(CancellationToken cancel)
        {
            lock (sync)
                state ??= AtomicJson.Read<SyncState>(statePath) ?? new SyncState();
            string token = Token();
            int failures = 0;
            while (!cancel.IsCancellationRequested)
            {
                string json;
                lock (sync) { json = snapshot; snapshot = null; idle = json == null; }
                if (json == null)
                {
                    try { await wake.WaitAsync(cancel).ConfigureAwait(false); }
                    catch (OperationCanceledException) { return; }
                    continue;
                }

                bool done;
                try { done = await Mirror(JsonUtility.FromJson<RaceSave.PlayerData>(json), token, cancel).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
                {
                    Debug.LogWarning("Race Ball profile sync failed: " + error.Message);
                    done = false;
                }

                if (done) { failures = 0; continue; }
                // Offline or server failure: keep the newest snapshot and retry with backoff.
                lock (sync) snapshot ??= json;
                failures++;
                try { await Task.Delay(TimeSpan.FromSeconds(Math.Min(120, Math.Pow(2, Math.Min(failures, 7)))), cancel).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
            }
        }

        private string Token()
        {
            string token = File.Exists(tokenPath) ? File.ReadAllText(tokenPath).Trim() : "";
            if (RemoteApi.ValidToken(token)) return token;
            token = AuthorityStore.Secret(32);
            AtomicJson.Write(tokenPath, token);
            return token;
        }

        /// <summary>Returns false when the API could not be reached and the snapshot should be retried.</summary>
        private async Task<bool> Mirror(RaceSave.PlayerData data, string token, CancellationToken cancel)
        {
            if (data == null || string.IsNullOrEmpty(data.name)) return true;   // registered once the driver picks a name

            if (state.playerId.Length == 0)
            {
                string alias = Guid.TryParse(data.id, out Guid parsed) ? parsed.ToString("N") : "";
                var create = new CreateRequest { token = token, displayName = data.name, description = data.description ?? "", localAlias = alias };
                RemoteApi.Response created = await api.Send("POST", "v1/profiles", JsonUtility.ToJson(create), null, cancel).ConfigureAwait(false);
                if (created.status == 409)
                {
                    // The alias belongs to another remote player: create this identity without claiming it.
                    Debug.LogWarning("Race Ball local profile is already linked to another remote player; the alias was not claimed.");
                    create.localAlias = "";
                    created = await api.Send("POST", "v1/profiles", JsonUtility.ToJson(create), null, cancel).ConfigureAwait(false);
                }
                if (!created.Ok) return Fail(created);
                Adopt(JsonUtility.FromJson<Profile>(created.body));
            }

            if (data.name != state.name || (data.description ?? "") != state.description)
            {
                string body = JsonUtility.ToJson(new Patch { displayName = data.name, description = data.description ?? "" });
                RemoteApi.Response patched = await api.Send("PATCH", "v1/me/profile", body, token, cancel, state.version).ConfigureAwait(false);
                if (patched.status == 412)
                {
                    // Edited on another device. The newer local edit wins after reading the current version.
                    Debug.Log("Race Ball profile changed remotely; applying the local edit on top of it.");
                    RemoteApi.Response fresh = await api.Send("GET", "v1/me/profile", null, token, cancel).ConfigureAwait(false);
                    if (!fresh.Ok) return Fail(fresh);
                    Adopt(JsonUtility.FromJson<Profile>(fresh.body));
                    patched = await api.Send("PATCH", "v1/me/profile", body, token, cancel, state.version).ConfigureAwait(false);
                }
                if (!patched.Ok) return Fail(patched);
                Adopt(JsonUtility.FromJson<Profile>(patched.body));
            }

            foreach (RaceSave.IndividualRaceResult result in data.individualResults ?? new List<RaceSave.IndividualRaceResult>())
            {
                if (string.IsNullOrEmpty(result.raceId) || state.synced.Contains(result.raceId)) continue;
                var payload = new Individual
                {
                    raceId = result.raceId, track = result.track, milliseconds = Math.Max(0, result.milliseconds),
                    completed = result.completed,
                    recordedUtc = string.IsNullOrEmpty(result.recordedUtc) ? DateTime.UtcNow.ToString("O") : result.recordedUtc
                };
                RemoteApi.Response sent = await api.Send("POST", "v1/me/individual-results", JsonUtility.ToJson(payload), token, cancel).ConfigureAwait(false);
                if (sent.Retry || sent.status is 401) return Fail(sent);
                if (!sent.Ok) Debug.LogWarning("Race Ball API declined personal result " + result.raceId + ": " + sent.status);
                lock (sync) state.synced.Add(result.raceId);   // accepted, replayed, or permanently declined
                Save();
            }

            // Skins 5–8 come from the authority identity; only personal skins are mirrored.
            if (data.equipped != state.equipped && data.equipped is >= 0 and <= 4)
            {
                var equip = new Equip { skinId = data.equipped, version = state.version };
                RemoteApi.Response equipped = await api.Send("PUT", "v1/me/equipped-skin", JsonUtility.ToJson(equip), token, cancel).ConfigureAwait(false);
                if (equipped.Retry) return Fail(equipped);
                if (equipped.Ok) Adopt(JsonUtility.FromJson<Profile>(equipped.body));
            }

            RemoteApi.Response progress = await api.Send("GET", "v1/me/progress", null, token, cancel).ConfigureAwait(false);
            if (!progress.Ok) return Fail(progress);
            TrackProgress[] tracks = JsonUtility.FromJson<Progress>(progress.body)?.tracks;
            if (tracks != null && mainThread != null) mainThread.Post(_ => Merge(tracks), null);
            lock (sync) state.lastError = "";
            Save();
            return true;
        }

        private void Adopt(Profile profile)
        {
            if (profile == null) return;
            lock (sync)
            {
                state.playerId = profile.playerId ?? state.playerId;
                state.name = profile.displayName ?? "";
                state.description = profile.description ?? "";
                state.equipped = profile.equippedSkinId;
                state.version = profile.version;
            }
            Save();
        }

        private bool Fail(RemoteApi.Response response)
        {
            lock (sync) state.lastError = response.status + " " + (response.body ?? "");
            Save();
            if (!response.Retry) Debug.LogWarning("Race Ball profile sync was declined: " + response.status);
            return !response.Retry;
        }

        private void Save()
        {
            string json;
            lock (sync) json = JsonUtility.ToJson(state, true);
            AtomicJson.Write(statePath, json);
        }

        /// <summary>Main thread: a valid personal best or completed track from another session is kept locally.</summary>
        private void Merge(TrackProgress[] tracks)
        {
            RaceSave.PlayerData profile = current;
            if (profile == null) return;
            bool changed = false;
            foreach (TrackProgress track in tracks.Where(t => t.track is >= 0 and <= 3 && t.finished > 0))
            {
                if ((profile.completed & (1 << track.track)) == 0) { profile.completed |= 1 << track.track; changed = true; }
                if (track.bestMs > 0 && (profile.best[track.track] == 0 || track.bestMs < profile.best[track.track]))
                {
                    profile.best[track.track] = track.bestMs;
                    changed = true;
                }
            }
            if (changed) local.SaveAsync(profile);
        }
    }
}
