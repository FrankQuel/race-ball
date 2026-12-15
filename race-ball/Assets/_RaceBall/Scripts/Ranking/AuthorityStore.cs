using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace RaceBall.StageThree
{
    internal sealed class AuthorityStore : ICompetitiveRepository
    {
        [Serializable]
        internal sealed class Account
        {
            public string credential;
            public RankingRow info = new();
        }

        [Serializable]
        private sealed class Database
        {
            public List<Account> accounts = new();
            public List<string> results = new();
            public List<OfficialResult> history = new();
        }

        private readonly string file;
        private Database data;
        public AuthorityStore(string file)
        {
            this.file = file;
            data = ReadDatabase(file) ?? ReadDatabase(file + ".bak");
            if (data == null && (File.Exists(file) || File.Exists(file + ".bak")))
                throw new IOException("The authority database and its backup could not be read.");
            data ??= new Database();
            data.accounts ??= new();
            data.results ??= new();
            data.history ??= new();
        }

        private static Database ReadDatabase(string path)
        {
            try { return AtomicJson.Read<Database>(path); }
            catch (ArgumentException) { return null; }
        }

        public RankingRow Authenticate(string current, string name, out string issued)
        {
            issued = "";
            if (!string.IsNullOrEmpty(current))
            {
                if (current.Length != 64) return null;
                string digest = Digest(current);
                return data.accounts.Find(account => account.credential == digest)?.info;
            }
            if (data.accounts.Count >= 50000) return null;
            issued = Secret(32);
            var account = new Account { credential = Digest(issued), info = new RankingRow { id = Guid.NewGuid().ToString("N"), name = name } };
            data.accounts.Add(account);
            try { Save(); }
            catch { data.accounts.Remove(account); throw; }
            return account.info;
        }

        public RankingRow[] Board() => data.accounts.Select(account => account.info).Where(row => row.tournaments > 0)
            .OrderByDescending(row => row.points).ThenByDescending(row => row.wins)
            .ThenBy(row => row.best == 0 ? int.MaxValue : row.best).ThenBy(row => row.id).Take(30).ToArray();

        public RankingRow Find(string id) => data.accounts.Find(account => account.info.id == id)?.info;

        // Read-only views used once to migrate an existing authority file to the remote database.
        internal IEnumerable<RankingRow> Accounts() => data.accounts.Where(account => !account.credential.StartsWith("offline/"))
            .Select(account => account.info).ToArray();
        internal IEnumerable<OfficialResult> History() => data.history.ToArray();

        public void Commit(OfficialResult official, bool includeBots)
        {
            if (data.results.Contains(official.id)) return;
            string old = JsonUtility.ToJson(data);
            data.results.Add(official.id);
            data.history.Add(official);
            foreach (var result in official.drivers)
            {
                RankingRow row = Find(result.id);
                if (row == null && includeBots && result.bot)
                {
                    row = new RankingRow { id = result.id, name = result.name };
                    data.accounts.Add(new Account { credential = "offline/" + row.id, info = row });
                }
                if (row == null) continue;
                row.name = result.name;
                if (!official.ranked)
                {
                    if (result.completed) row.online++;
                    continue;
                }
                row.tournaments++;
                if (!result.completed) continue;
                row.completed++;
                if (result.place == 1) row.wins++;
                if (result.place == 2) row.seconds++;
                if (result.place == 3) row.thirds++;
                row.points += result.points;
                if (row.best == 0 || result.totalMilliseconds < row.best) row.best = result.totalMilliseconds;
            }

            try { Save(); }
            catch { data = JsonUtility.FromJson<Database>(old); throw; }
        }

        private void Save() => AtomicJson.Write(file, JsonUtility.ToJson(data));

        public static string Secret(int size)
        {
            using var random = RandomNumberGenerator.Create();
            var bytes = new byte[size];
            random.GetBytes(bytes);
            return BitConverter.ToString(bytes).Replace("-", "");
        }

        private static string Digest(string value)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
        }
    }
}
