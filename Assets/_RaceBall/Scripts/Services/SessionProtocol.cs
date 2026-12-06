using System;
using UnityEngine;

namespace RaceBall.StageThree
{
    public enum SessionPhase { Lobby, Loading, Racing, Results, Closed, Awards, Vote }
    public enum RematchVote { Waiting, Accepted, Declined }

    [Serializable]
    public sealed class RaceMember
    {
        public string id, name;
        public int skin, slot;
        public bool ready, connected = true, bot, loaded;
        public int checkpoint, respawnSequence, unlockedReward;
        public RematchVote vote;
        public float segment;
        public int[] times = { -2, -2, -2, -2 };
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
    }

    [Serializable]
    public sealed class RaceRoom
    {
        public string code, id, sessionId, host;
        public bool ranked;
        public int track, heat;
        public SessionPhase phase;
        public RaceMember[] players = Array.Empty<RaceMember>();
        public double startsAt, closesAt, resultsAt, phaseEndsAt;
        public int revision;
        public bool TournamentOver => ranked && heat == 3 && phase == SessionPhase.Results;
        public bool ReturnToCompetitiveLobby;
        public string RaceId => id + "/" + heat;
    }

    [Serializable]
    public sealed class TransformSample
    {
        public Vector3 position;
        public Quaternion rotation;
    }

    [Serializable]
    public sealed class SessionMessage
    {
        public const int Current = 5;
        public int version = Current;
        public string type, name, token, code, error, id;
        public int value, sequence, online, ranked, wins;
        public bool jump, ready;
        public float x, z;
        public double clock, requestClock;
        public RaceRoom room;
        public RankingRow[] board;
        public TransformSample[] obstacles;
    }

    [Serializable]
    public sealed class RankingRow
    {
        public string id, name;
        public int tournaments, completed, wins, seconds, thirds, best, points, online;
    }

    public interface ISessionLink : IDisposable
    {
        event Action<SessionMessage> Received;
        event Action<string> Closed;
        void Send(SessionMessage value);
        void Pump();
    }
}
