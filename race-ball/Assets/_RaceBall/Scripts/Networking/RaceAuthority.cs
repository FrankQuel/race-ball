using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Assembly-CSharp-Editor")]

namespace RaceBall.StageThree
{
    internal sealed class RaceAuthority
    {
        internal sealed class DriverInput
        {
            public Vector2 direction;
            public bool jump;
            public int sequence = -1;
            public double last, lease;
        }

        private readonly Dictionary<string, DriverInput> input = new();
        private static readonly int[] DefaultTracks = { 0, 1, 2, 3 };
        private readonly Func<double> clock;
        private readonly Func<bool> raceSlotAvailable;
        private readonly double raceLimit;
        private readonly double finishGrace, voteLimit;
        private double deadline, rejectVoteAt;
        private bool authorityLoaded, rankedStarted;
        public RaceAuthority(Func<double> clock, double raceLimit = 300, double finishGrace = 75,
            double voteLimit = 25, Func<bool> raceSlotAvailable = null)
        {
            this.clock = clock;
            this.raceSlotAvailable = raceSlotAvailable ?? (() => true);
            this.raceLimit = raceLimit;
            this.finishGrace = finishGrace;
            this.voteLimit = voteLimit;
        }

        public RaceRoom Room { get; private set; }
        public event Action Changed;
        public event Action<RaceRoom> ValidateResult;
        public event Action<int> LoadHeat;
        public DriverInput Input(string id) => input.TryGetValue(id, out DriverInput driver) ? driver : null;

        public string Join(string id, string name, int skin, string operation, string code)
        {
            if (Room != null && Room.phase != SessionPhase.Closed)
            {
                var existing = Room.players.FirstOrDefault(player => player.id == id);
                if (existing != null)
                {
                    if (operation != "reconnect" && !(Room.phase == SessionPhase.Lobby && operation == "join"))
                        return "This player is already in a session.";
                    if (Room.phase == SessionPhase.Lobby && operation == "join" &&
                        !string.Equals(code, Room.code, StringComparison.OrdinalIgnoreCase)) return "Room not found or closed.";
                    existing.connected = true;
                    input[id].lease = 0;
                    Publish();
                    return null;
                }
            }
            if (operation == "reconnect") return "The previous session is no longer available.";

            if (Room == null || Room.phase == SessionPhase.Closed)
            {
                if (operation == "join") return "Room not found or closed.";
                bool ranked = operation == "queue";
                Room = new RaceRoom { sessionId = Guid.NewGuid().ToString("N"), host = id, ranked = ranked,
                    code = InviteCode(), phase = SessionPhase.Lobby };
                input.Clear();
                rankedStarted = false;
            }
            else
            {
                if (operation == "create") return "This server already has an active room.";
                if (operation == "join" && (Room.ranked || !string.Equals(code, Room.code, StringComparison.OrdinalIgnoreCase)))
                    return "Room not found or closed.";
                if (operation == "queue" && !Room.ranked) return "The competitive queue is busy on this server.";
                if (Room.phase != SessionPhase.Lobby) return "The race has already started.";
                if (Room.players.Length >= 3) return "This room is full.";
            }

            var player = new RaceMember { id = id, name = name, skin = skin, ready = Room.ranked };
            int slot = 0;
            while (Room.players.Any(x => x.slot == slot)) slot++;
            player.slot = slot;
            Room.players = Room.players.Append(player).ToArray();
            input[id] = new DriverInput();
            Publish();
            TryStartRanked();
            return null;
        }

        public string Command(string id, SessionMessage command)
        {
            RaceMember member = Room?.players.FirstOrDefault(x => x.id == id);
            if (member == null || Room.phase == SessionPhase.Closed || !member.connected) return "A room is required.";
            switch (command.type)
            {
                case "track":
                    if (Room.ranked || Room.phase != SessionPhase.Lobby || id != Room.host || command.value is < 0 or > 3)
                        return "Only the host can change the track in the lobby.";
                    if (Room.track != command.value)
                    {
                        Room.track = command.value;
                        foreach (var p in Room.players) p.ready = false;
                        Publish();
                    }
                    break;
                case "ready":
                    if (Room.ranked || Room.phase != SessionPhase.Lobby) return "Ready is available in the private lobby.";
                    member.ready = command.ready;
                    Publish();
                    break;
                case "start":
                    if (Room.ranked || Room.phase != SessionPhase.Lobby || id != Room.host || Room.players.Length < 2
                        || Room.players.Any(player => !player.ready || !player.connected))
                        return "At least two ready players are required.";
                    Begin();
                    break;
                case "loaded":
                    if (Room.phase != SessionPhase.Loading || command.id != Room.RaceId || member.loaded) return null;
                    member.loaded = true;
                    Publish();
                    break;
                case "drive":
                    if (Room.phase != SessionPhase.Racing || member.times[Room.heat] != -2 || clock() < Room.startsAt
                        || command.id != Room.RaceId || float.IsNaN(command.x) || float.IsInfinity(command.x)
                        || float.IsNaN(command.z) || float.IsInfinity(command.z)) return null;
                    DriverInput driver = input[id];
                    // Jumps travel on the reliable channel and may arrive after newer unreliable steering samples.
                    if (command.sequence <= driver.sequence) { driver.jump |= command.jump; return null; }
                    driver.sequence = command.sequence;
                    driver.direction = Vector2.ClampMagnitude(new Vector2(command.x, command.z), 1);
                    driver.jump |= command.jump;
                    driver.last = clock();
                    break;
                case "vote":
                    if (Room.phase != SessionPhase.Vote || command.id != Room.id || clock() >= Room.phaseEndsAt
                        || rejectVoteAt > 0 || member.vote != RematchVote.Waiting) return null;
                    member.vote = command.ready ? RematchVote.Accepted : RematchVote.Declined;
                    if (!command.ready) rejectVoteAt = clock() + 1;
                    Publish();
                    if (Room.players.All(p => p.connected && p.vote == RematchVote.Accepted)) Begin();
                    break;
                case "leave":
                    Remove(id, true);
                    break;
            }
            return null;
        }

        public bool AddBot(string caller)
        {
            if (Room == null || Room.phase != SessionPhase.Lobby || caller != Room.host || Room.players.Length >= 3) return false;
            int slot = 0;
            while (Room.players.Any(x => x.slot == slot)) slot++;
            var bot = new RaceMember { id = "practice-" + slot, slot = slot, name = slot == 1 ? "Vector" : "Apex",
                skin = slot == 1 ? 2 : 4, bot = true, ready = Room.ranked };
            Room.players = Room.players.Append(bot).ToArray();
            input[bot.id] = new DriverInput();
            Publish();
            if (Room.ranked && Room.players.Length == 3) Begin();
            return true;
        }

        public void ChangeBot(int slot, bool ready, bool cycle)
        {
            var bot = Room?.players.FirstOrDefault(p => p.bot && p.slot == slot);
            if (bot == null || Room.phase != SessionPhase.Lobby) return;
            if (cycle) bot.skin = (bot.skin + 1) % 9;
            else bot.ready = ready;
            Publish();
        }

        public void Remove(string id, bool intentional)
        {
            RaceMember member = Room?.players.FirstOrDefault(x => x.id == id);
            if (member == null) return;
            if (Room.phase == SessionPhase.Lobby)
            {
                if (id == Room.host && !Room.ranked) { EndRoom(); return; }
                Room.players = Room.players.Where(x => x != member).ToArray();
                input.Remove(id);
                if (Room.players.Length == 0) { EndRoom(); return; }
                if (id == Room.host) Room.host = Room.players[0].id;
            }
            else
            {
                member.connected = false;
                input[member.id].direction = Vector2.zero;
                input[member.id].jump = false;
                input[member.id].lease = clock() + (intentional ? 0 : 12);
                if (intentional && member.times[Room.heat] == -2) member.times[Room.heat] = -1;
                if (Room.phase == SessionPhase.Vote) rejectVoteAt = clock() + 1;
            }
            Publish();
        }

        internal bool OpenRankedLobby => Room is { ranked: true, phase: SessionPhase.Lobby } && Room.players.Length < 3;
        internal bool ReadyRankedLobby => Room is { ranked: true, phase: SessionPhase.Lobby }
            && Room.players.Length == 3 && Room.players.All(player => player.connected);

        internal void TryStartRanked()
        {
            if (ReadyRankedLobby && raceSlotAvailable()) Begin();
        }

        private void Begin()
        {
            Room.id = Guid.NewGuid().ToString("N");
            Room.ReturnToCompetitiveLobby = false;
            rejectVoteAt = 0;
            for (int i = 0; i < Room.players.Length; i++)
            {
                RaceMember player = Room.players[i];
                player.slot = i;
                player.vote = RematchVote.Waiting;
                player.unlockedReward = 0;
                Array.Fill(player.times, -2);
            }
            Room.heat = 0;
            Load();
        }

        private void Load()
        {
            if (Room.ranked) Room.track = DefaultTracks[Room.heat];
            Room.phase = SessionPhase.Loading;
            Room.startsAt = 0;
            Room.closesAt = 0;
            Room.resultsAt = Room.phaseEndsAt = 0;
            deadline = clock() + 30;
            authorityLoaded = false;
            foreach (RaceMember player in Room.players)
            {
                player.loaded = player.bot;
                player.segment = 0;
                player.checkpoint = 0;
                player.respawnSequence = 0;
                player.rotation = Quaternion.identity;
                player.position = Vector3.zero;
                if (!player.connected && input[player.id].lease <= clock()) player.times[Room.heat] = -1;
                DriverInput driver = input[player.id];
                driver.sequence = -1; driver.direction = Vector2.zero; driver.jump = false;
            }
            Publish();
            LoadHeat?.Invoke(Room.track);
        }

        public void AuthorityLoaded() => authorityLoaded = true;

        public void Tick()
        {
            if (Room == null || Room.phase == SessionPhase.Closed) return;
            double now = clock();
            if (Room.phase == SessionPhase.Loading)
            {
                bool timedOut = now >= deadline;
                bool ready = Room.players.All(p => p.times[Room.heat] == -1 || (p.connected && p.loaded));
                if (!authorityLoaded)
                {
                    if (timedOut) EndRoom();
                    return;
                }
                if (!ready && !timedOut) return;
                int active = Room.players.Count(p => p.connected && p.loaded && p.times[Room.heat] == -2);
                bool opening = Room.heat == 0;
                if (opening && (active < 2 || (Room.ranked && active != 3))) { EndRoom(); return; }
                if (Room.ranked && opening) rankedStarted = true;
                foreach (RaceMember player in Room.players)
                    if (!player.loaded || !player.connected) player.times[Room.heat] = -1;
                Room.startsAt = now + 3.5;
                Room.closesAt = Room.startsAt + raceLimit;
                Room.phase = SessionPhase.Racing;
                Publish();
            }
            else if (Room.phase == SessionPhase.Racing)
            {
                foreach (RaceMember player in Room.players)
                    if (player.times[Room.heat] == -2 && ((!player.connected && input[player.id].lease <= now) || now >= Room.closesAt))
                        player.times[Room.heat] = -1;
                if (Room.players.All(p => p.times[Room.heat] != -2)) Complete();
            }
            else if (Room.phase == SessionPhase.Results && now >= Room.phaseEndsAt)
            {
                if (Room.ranked && Room.heat < 3)
                {
                    Room.heat++;
                    Load();
                }
                else if (Room.ranked)
                {
                    Room.phase = SessionPhase.Awards;
                    Room.phaseEndsAt = now + 7;
                    Publish();
                }
                else OpenVote(now);
            }
            else if (Room.phase == SessionPhase.Awards && now >= Room.phaseEndsAt) OpenVote(now);
            else if (Room.phase == SessionPhase.Vote && (now >= Room.phaseEndsAt || (rejectVoteAt > 0 && now >= rejectVoteAt)))
                RejectRematch();
        }

        public void Finish(RaceMember member)
        {
            if (Room.phase != SessionPhase.Racing || member.times[Room.heat] != -2 || clock() < Room.startsAt) return;
            if (clock() >= Room.closesAt) return;
            bool first = !Room.players.Any(p => p.times[Room.heat] >= 0);
            member.times[Room.heat] = Mathf.Max(1, (int)((clock() - Room.startsAt) * 1000));
            if (first) Room.closesAt = Math.Min(Room.closesAt, clock() + finishGrace);
            Publish();
        }

        private void Complete()
        {
            Room.phase = SessionPhase.Results;
            if (!Room.ranked && Room.players.Any(player => player.connected) && !Room.players.Any(player => player.id == Room.host && player.connected))
                Room.host = Room.players.First(player => player.connected).id;
            Room.resultsAt = clock() + .35;
            Room.phaseEndsAt = clock() + 7;
            if (!Room.ranked || (Room.heat == 3 && rankedStarted)) ValidateResult?.Invoke(Room);
            Publish();
        }

        private void OpenVote(double now)
        {
            Room.phase = SessionPhase.Vote;
            Room.phaseEndsAt = now + voteLimit;
            rejectVoteAt = Room.players.Any(p => !p.connected) ? now + 1.5 : 0;
            foreach (RaceMember participant in Room.players)
                participant.vote = participant.bot && participant.connected ? RematchVote.Accepted : RematchVote.Waiting;
            Publish();
        }

        private void RejectRematch()
        {
            if (Room.ranked)
            {
                Room.ReturnToCompetitiveLobby = true;
                EndRoom();
                return;
            }
            Room.players = Room.players.Where(p => p.connected).ToArray();
            if (Room.players.Length == 0) { EndRoom(); return; }
            if (Room.players.All(p => p.id != Room.host)) Room.host = Room.players[0].id;
            foreach (var p in Room.players) p.ready = false;
            Room.phase = SessionPhase.Lobby;
            Publish();
        }

        public void Reset() { if (Room != null && Room.phase != SessionPhase.Closed) EndRoom(); }

        private void EndRoom() { Room.phase = SessionPhase.Closed; Publish(); }
        private void Publish() { Room.revision++; Changed?.Invoke(); }
        private static string InviteCode() => AuthorityStore.Secret(3);
    }
}

