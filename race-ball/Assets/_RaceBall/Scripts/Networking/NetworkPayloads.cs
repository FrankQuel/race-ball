using System;
using System.Text;
using Unity.Netcode;
using UnityEngine;

namespace RaceBall.StageThree
{
    /// <summary>Binary serialization helpers shared by every Netcode payload (null-safe and bounded on read).</summary>
    internal static class Wire
    {
        private const int MaximumItems = 64;
        private const int MaximumText = 512;

        public static void Text<T>(BufferSerializer<T> serializer, ref string value) where T : IReaderWriter
        {
            if (serializer.IsWriter) value ??= "";
            serializer.SerializeValue(ref value);
            if (serializer.IsReader && value.Length > MaximumText) throw new OverflowException("Text too long.");
        }

        public static void Enum<T, TEnum>(BufferSerializer<T> serializer, ref TEnum value)
            where T : IReaderWriter where TEnum : unmanaged, System.Enum
        {
            int raw = serializer.IsWriter ? Convert.ToInt32(value) : 0;
            serializer.SerializeValue(ref raw);
            if (serializer.IsReader)
            {
                if (!System.Enum.IsDefined(typeof(TEnum), raw)) throw new OverflowException("Invalid enumeration value.");
                value = (TEnum)System.Enum.ToObject(typeof(TEnum), raw);
            }
        }

        public static void Times<T>(BufferSerializer<T> serializer, ref int[] times) where T : IReaderWriter
        {
            if (serializer.IsWriter && (times == null || times.Length != 4)) times = new[] { -2, -2, -2, -2 };
            if (serializer.IsReader) times = new int[4];
            for (int i = 0; i < 4; i++) serializer.SerializeValue(ref times[i]);
        }

        public static void Items<T, TItem>(BufferSerializer<T> serializer, ref TItem[] items)
            where T : IReaderWriter where TItem : class, INetworkSerializable, new()
        {
            int count = serializer.IsWriter ? items?.Length ?? 0 : 0;
            serializer.SerializeValue(ref count);
            if (serializer.IsReader)
            {
                if (count is < 0 or > MaximumItems) throw new OverflowException("Too many items.");
                items = new TItem[count];
            }
            for (int i = 0; i < count; i++)
            {
                if (serializer.IsReader) items[i] = new TItem();
                items[i].NetworkSerialize(serializer);
            }
        }

        /// <summary>Connection approval payload: protocol version, display name and the saved server identity.</summary>
        public static byte[] Hello(string name, string token)
        {
            using var writer = new FastBufferWriter(256, Unity.Collections.Allocator.Temp, 2048);
            writer.WriteValueSafe(SessionProtocol.Version);
            writer.WriteValueSafe(name ?? "");
            writer.WriteValueSafe(token ?? "");
            return writer.ToArray();
        }

        public static bool TryReadHello(byte[] payload, out ushort version, out string name, out string token)
        {
            version = 0; name = token = "";
            if (payload == null || payload.Length < 2 || payload.Length > 2048) return false;
            try
            {
                using var reader = new FastBufferReader(payload, Unity.Collections.Allocator.Temp);
                reader.ReadValueSafe(out version);
                if (version != SessionProtocol.Version) return true;
                reader.ReadValueSafe(out name);
                reader.ReadValueSafe(out token);
                return name.Length <= MaximumText && token.Length <= MaximumText;
            }
            catch (Exception error) when (error is OverflowException or IndexOutOfRangeException or ArgumentException)
            {
                return false;
            }
        }
    }

    /// <summary>Sent once after approval: the authority identity of this player and the server clock epoch.</summary>
    public sealed class SessionGreeting : INetworkSerializable
    {
        public string id, token;
        public double epoch;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            Wire.Text(serializer, ref id);
            Wire.Text(serializer, ref token);
            serializer.SerializeValue(ref epoch);
        }
    }

    /// <summary>Reliable room state, sent to the members of a room whenever the authority publishes a change.</summary>
    public sealed class RoomUpdate : INetworkSerializable
    {
        public RaceRoom room;
        public double epoch;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            if (serializer.IsReader) room = new RaceRoom();
            room.NetworkSerialize(serializer);
            serializer.SerializeValue(ref epoch);
        }
    }

    /// <summary>One driver inside a <see cref="MotionFrame"/>.</summary>
    public sealed class MotionSample : INetworkSerializable
    {
        public int index, checkpoint, respawnSequence;
        public float segment;
        public Vector3 position;
        public Quaternion rotation;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref index);
            serializer.SerializeValue(ref checkpoint);
            serializer.SerializeValue(ref respawnSequence);
            serializer.SerializeValue(ref segment);
            serializer.SerializeValue(ref position);
            serializer.SerializeValue(ref rotation);
        }
    }

    /// <summary>
    /// Unreliable racing snapshot (about 20 per second): marble poses, progress and moving decks. A lost frame is
    /// simply replaced by the next one, so the race never waits for a retransmission.
    /// </summary>
    public sealed class MotionFrame : INetworkSerializable
    {
        public string raceId;
        public int sequence;
        public double epoch;
        public MotionSample[] players = Array.Empty<MotionSample>();
        public TransformSample[] obstacles = Array.Empty<TransformSample>();

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            Wire.Text(serializer, ref raceId);
            serializer.SerializeValue(ref sequence);
            serializer.SerializeValue(ref epoch);
            Wire.Items(serializer, ref players);
            Wire.Items(serializer, ref obstacles);
        }
    }

    public sealed class RankingBoard : INetworkSerializable
    {
        public RankingRow[] rows = Array.Empty<RankingRow>();

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter => Wire.Items(serializer, ref rows);
    }

    public sealed class SessionText : INetworkSerializable
    {
        public string text;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter => Wire.Text(serializer, ref text);
    }

    /// <summary>PEM helpers for the DTLS certificate of the dedicated server.</summary>
    internal static class Pem
    {
        public static string Encode(string label, byte[] der)
        {
            var text = new StringBuilder("-----BEGIN " + label + "-----\n");
            string body = Convert.ToBase64String(der);
            for (int i = 0; i < body.Length; i += 64) text.Append(body, i, Math.Min(64, body.Length - i)).Append('\n');
            return text.Append("-----END " + label + "-----\n").ToString();
        }

        public static bool TryDecode(string pem, string label, out byte[] der)
        {
            der = null;
            if (string.IsNullOrWhiteSpace(pem)) return false;
            string begin = "-----BEGIN " + label + "-----", end = "-----END " + label + "-----";
            int start = pem.IndexOf(begin, StringComparison.Ordinal), stop = pem.IndexOf(end, StringComparison.Ordinal);
            if (start < 0 || stop <= start) return false;
            try { der = Convert.FromBase64String(pem.Substring(start + begin.Length, stop - start - begin.Length).Trim()); }
            catch (FormatException) { return false; }
            return der.Length > 0;
        }
    }
}
