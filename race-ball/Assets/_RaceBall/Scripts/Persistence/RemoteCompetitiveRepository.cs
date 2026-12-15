using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace RaceBall.StageThree
{
    /// <summary>
    /// Competitive repository of the dedicated authority when RACE_BALL_STORAGE=remote.
    /// The local AuthorityStore stays the durable journal the authority decides with (accounts, skin checks,
    /// credits), so a race never waits for the network. Every account and official result is also written to a
    /// durable outbox and replayed to the API with its idempotent key until a receipt arrives (guide section 7.6).
    /// The board shows the central PostgreSQL ranking once the outbox is drained.
    /// </summary>
    internal sealed class RemoteCompetitiveRepository : ICompetitiveRepository
    {
        [Serializable]
        internal sealed class Entry
        {
            public string kind, key, json;
            public int attempts;
            public long nextAttemptTicks;
            public string lastError;
        }

        [Serializable]
        internal sealed class Outbox
        {
            public bool imported;
            public List<Entry> entries = new();
            public List<Entry> rejected = new();
        }

        [Serializable] private sealed class PlayerRegistration { public string id, name; }
        [Serializable] private sealed class BoardPage { public RankingRow[] items; }

        private static readonly TimeSpan BoardRefresh = TimeSpan.FromSeconds(30);
        private readonly AuthorityStore local;
        private readonly RemoteApi api;
        private readonly string token, outboxPath;
        private readonly object sync = new();
        private readonly Outbox outbox;
        private readonly SemaphoreSlim wake = new(0);
        private readonly CancellationTokenSource stop = new();
        private RankingRow[] remoteBoard;
        private DateTime boardAt;
        private bool warnedOffline;

        internal RemoteCompetitiveRepository(AuthorityStore local, RemoteApi api, string token, string outboxPath)
        {
            this.local = local;
            this.api = api;
            this.token = token;
            this.outboxPath = outboxPath;
            outbox = AtomicJson.Read<Outbox>(outboxPath) ?? AtomicJson.Read<Outbox>(outboxPath + ".bak") ?? new Outbox();
            outbox.entries ??= new List<Entry>();
            outbox.rejected ??= new List<Entry>();
            ImportExisting();
            Application.quitting += () => stop.Cancel();
            Task.Run(() => Run(stop.Token));
        }

        public int Pending { get { lock (sync) return outbox.entries.Count; } }
        public int Rejected { get { lock (sync) return outbox.rejected.Count; } }

        // One-time migration (guide section 7): accounts and validated history already in the local JSON are
        // queued once. Simulator and bot results are excluded; the API rejects anything that fails its rules.
        private void ImportExisting()
        {
            lock (sync)
            {
                if (outbox.imported) return;
                foreach (RankingRow account in local.Accounts())
                    if (!account.id.StartsWith("practice-", StringComparison.Ordinal)) EnqueuePlayer(account.id, account.name);
                foreach (OfficialResult result in local.History()) EnqueueResult(result);
                outbox.imported = true;
                Persist();
            }
        }

        public RankingRow Authenticate(string current, string name, out string issued)
        {
            RankingRow account = local.Authenticate(current, name, out issued);
            if (account != null && issued.Length > 0)
                lock (sync) { EnqueuePlayer(account.id, account.name); Persist(); }
            return account;
        }

        public RankingRow Find(string id) => local.Find(id);

        public RankingRow[] Board()
        {
            lock (sync)
                if (remoteBoard != null && outbox.entries.Count == 0 && DateTime.UtcNow - boardAt < BoardRefresh + BoardRefresh)
                    return remoteBoard;
            return local.Board();
        }

        public void Commit(OfficialResult result, bool includeBots)
        {
            local.Commit(result, includeBots);
            lock (sync) { EnqueueResult(result); Persist(); }
        }

        private void EnqueuePlayer(string id, string name)
        {
            if (outbox.entries.Any(e => e.kind == "player" && e.key == id)) return;
            outbox.entries.Add(new Entry { kind = "player", key = id, json = JsonUtility.ToJson(new PlayerRegistration { id = id, name = name }) });
            wake.Release();
        }

        private void EnqueueResult(OfficialResult result)
        {
            if (result?.drivers == null || result.drivers.Any(driver => driver.bot)) return;
            if (outbox.entries.Any(e => e.key == result.id)) return;
            outbox.entries.Add(new Entry { kind = result.ranked ? "tournament" : "race", key = result.id, json = JsonUtility.ToJson(result) });
            wake.Release();
        }

        private void Persist() => AtomicJson.Write(outboxPath, JsonUtility.ToJson(outbox, true));

        private static string PathFor(string kind) => kind switch
        {
            "player" => "v1/authority/players",
            "race" => "v1/authority/race-results",
            _ => "v1/authority/tournament-results"
        };

        private async Task Run(CancellationToken cancel)
        {
            while (!cancel.IsCancellationRequested)
            {
                try
                {
                    Entry next;
                    lock (sync) next = outbox.entries.FirstOrDefault(e => e.nextAttemptTicks <= DateTime.UtcNow.Ticks);
                    if (next != null) { await Deliver(next, cancel).ConfigureAwait(false); continue; }
                    if (DateTime.UtcNow - boardAt > BoardRefresh) await RefreshBoard(cancel).ConfigureAwait(false);
                    await wake.WaitAsync(TimeSpan.FromSeconds(5), cancel).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    Debug.LogWarning("Race Ball outbox could not be saved: " + error.Message);
                    await Task.Delay(5000, cancel).ContinueWith(_ => { }).ConfigureAwait(false);
                }
            }
        }

        private async Task Deliver(Entry entry, CancellationToken cancel)
        {
            RemoteApi.Response response = await api.Send("POST", PathFor(entry.kind), entry.json, token, cancel).ConfigureAwait(false);
            lock (sync)
            {
                if (response.Ok)
                {
                    outbox.entries.Remove(entry);
                    warnedOffline = false;
                }
                else if (response.Retry || response.status is 401 or 403)
                {
                    // Keep the event and retry with the same key; the API returns the stored receipt on replay.
                    entry.attempts++;
                    entry.lastError = response.status + " " + Shorten(response.body);
                    entry.nextAttemptTicks = DateTime.UtcNow.AddSeconds(Math.Min(300, Math.Pow(2, Math.Min(entry.attempts, 9)))).Ticks;
                    if (!warnedOffline)
                        Debug.LogWarning("Race Ball data API unavailable (" + entry.lastError + "). Results stay queued in " + outboxPath);
                    warnedOffline = true;
                }
                else
                {
                    // 400/409/422: replaying cannot succeed. Keep it for the operator's audit, outside the queue.
                    entry.lastError = response.status + " " + Shorten(response.body);
                    outbox.entries.Remove(entry);
                    outbox.rejected.Add(entry);
                    Debug.LogError("Race Ball data API rejected " + entry.kind + " " + entry.key + ": " + entry.lastError);
                }
                Persist();
            }
        }

        private async Task RefreshBoard(CancellationToken cancel)
        {
            boardAt = DateTime.UtcNow;
            RemoteApi.Response response = await api.Send("GET", "v1/leaderboard?limit=30", null, token, cancel).ConfigureAwait(false);
            if (!response.Ok) return;
            try
            {
                RankingRow[] rows = JsonUtility.FromJson<BoardPage>(response.body)?.items;
                if (rows != null) lock (sync) remoteBoard = rows;
            }
            catch (ArgumentException) { }
        }

        private static string Shorten(string text) => string.IsNullOrEmpty(text) ? "" : text.Length <= 240 ? text : text.Substring(0, 240);
    }
}
