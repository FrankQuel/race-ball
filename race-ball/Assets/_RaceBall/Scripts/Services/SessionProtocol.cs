using System;
using Unity.Netcode;
using UnityEngine;

namespace RaceBall.StageThree
{
    public enum SessionPhase { Lobby, Loading, Racing, Results, Closed, Awards, Vote }
    public enum RematchVote { Waiting, Accepted, Declined }

    /// <summary>Wire version checked in the Netcode connection approval. Raise it on every incompatible change.</summary>
    public static class SessionProtocol
    {
        public const ushort Version = 8;
    }

    [Serializable]
    public sealed class RaceMember : INetworkSerializable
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

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            Wire.Text(serializer, ref id);
            Wire.Text(serializer, ref name);
            serializer.SerializeValue(ref skin);
            serializer.SerializeValue(ref slot);
            serializer.SerializeValue(ref ready);
            serializer.SerializeValue(ref connected);
            serializer.SerializeValue(ref bot);
            serializer.SerializeValue(ref loaded);
            serializer.SerializeValue(ref checkpoint);
            serializer.SerializeValue(ref respawnSequence);
            serializer.SerializeValue(ref unlockedReward);
            Wire.Enum(serializer, ref vote);
            serializer.SerializeValue(ref segment);
            Wire.Times(serializer, ref times);
            serializer.SerializeValue(ref position);
            serializer.SerializeValue(ref rotation);
        }
    }

    [Serializable]
    public sealed class RaceRoom : INetworkSerializable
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

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            Wire.Text(serializer, ref code);
            Wire.Text(serializer, ref id);
            Wire.Text(serializer, ref sessionId);
            Wire.Text(serializer, ref host);
            serializer.SerializeValue(ref ranked);
            serializer.SerializeValue(ref track);
            serializer.SerializeValue(ref heat);
            Wire.Enum(serializer, ref phase);
            Wire.Items(serializer, ref players);
            serializer.SerializeValue(ref startsAt);
            serializer.SerializeValue(ref closesAt);
            serializer.SerializeValue(ref resultsAt);
            serializer.SerializeValue(ref phaseEndsAt);
            serializer.SerializeValue(ref revision);
            serializer.SerializeValue(ref ReturnToCompetitiveLobby);
            if (serializer.IsReader && (track is < 0 or > 3 || heat is < 0 or > 3)) throw new OverflowException("Invalid room.");
        }
    }

    [Serializable]
    public sealed class TransformSample : INetworkSerializable
    {
        public Vector3 position;
        public Quaternion rotation;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref position);
            serializer.SerializeValue(ref rotation);
        }
    }

    /// <summary>
    /// A player request to the race authority (create, join, queue, ready, drive, vote...). The development
    /// simulator passes it directly to <see cref="RaceAuthority"/>; online it travels as a Netcode RPC argument.
    /// </summary>
    [Serializable]
    public sealed class SessionMessage : INetworkSerializable
    {
        public string type, name, code, id;
        public int value, sequence;
        public bool jump, ready;
        public float x, z;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            Wire.Text(serializer, ref type);
            Wire.Text(serializer, ref name);
            Wire.Text(serializer, ref code);
            Wire.Text(serializer, ref id);
            serializer.SerializeValue(ref value);
            serializer.SerializeValue(ref sequence);
            serializer.SerializeValue(ref jump);
            serializer.SerializeValue(ref ready);
            serializer.SerializeValue(ref x);
            serializer.SerializeValue(ref z);
        }
    }

    [Serializable]
    public sealed class RankingRow : INetworkSerializable
    {
        public string id, name;
        public int tournaments, completed, wins, seconds, thirds, best, points, online;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            Wire.Text(serializer, ref id);
            Wire.Text(serializer, ref name);
            serializer.SerializeValue(ref tournaments);
            serializer.SerializeValue(ref completed);
            serializer.SerializeValue(ref wins);
            serializer.SerializeValue(ref seconds);
            serializer.SerializeValue(ref thirds);
            serializer.SerializeValue(ref best);
            serializer.SerializeValue(ref points);
            serializer.SerializeValue(ref online);
        }
    }
}
