using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using UnityEngine;

namespace RaceBall.StageThree
{
    public sealed class TlsSessionLink : ISessionLink
    {
        private const int MaximumFrame = 65536;
        private readonly TcpClient client;
        private readonly BlockingCollection<string> outbound = new(96);
        private readonly ConcurrentQueue<string> inbound = new();
        private int queuedInbound, stopped;
        private string reason;
        public event Action<SessionMessage> Received;
        public event Action<string> Closed;
        public bool Dead => Volatile.Read(ref stopped) != 0;

        public TlsSessionLink(string host, int port, string fingerprint)
        {
            client = new TcpClient();
            Start(() =>
            {
                if (!client.ConnectAsync(host, port).Wait(TimeSpan.FromSeconds(7)))
                    throw new IOException("Connection timed out.");
                var stream = NewStream((_, cert, _, _) => cert != null &&
                    string.Equals(Fingerprint(cert), fingerprint, StringComparison.OrdinalIgnoreCase));
                stream.AuthenticateAsClient(host, null, SslProtocols.Tls12, false);
                return stream;
            });
        }

        public TlsSessionLink(TcpClient connection, X509Certificate2 certificate)
        {
            client = connection;
            Start(() =>
            {
                var stream = NewStream(null);
                stream.AuthenticateAsServer(certificate, false, SslProtocols.Tls12, false);
                return stream;
            });
        }

        private static string Fingerprint(X509Certificate certificate)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(certificate.GetRawCertData())).Replace("-", "");
        }

        private SslStream NewStream(RemoteCertificateValidationCallback validate)
        {
            client.NoDelay = true;
            client.ReceiveTimeout = 14000;
            client.SendTimeout = 5000;
            return new SslStream(client.GetStream(), false, validate);
        }

        private void Start(Func<SslStream> open)
        {
            new Thread(() =>
            {
                try
                {
                    using SslStream stream = open();
                    stream.ReadTimeout = 14000;
                    stream.WriteTimeout = 5000;
                    var sender = new Thread(() => WriteFrames(stream)) { IsBackground = true, Name = "Race Ball TLS writer" };
                    sender.Start();
                    ReadFrames(stream);
                }
                catch (AuthenticationException) { Stop("The server certificate could not be verified."); }
                catch (Exception) { Stop("The server connection was closed or unavailable."); }
            }) { IsBackground = true, Name = "Race Ball TLS reader" }.Start();
        }

        private void ReadFrames(Stream stream)
        {
            var header = new byte[4];
            while (!Dead)
            {
                ReadExact(stream, header);
                int length = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(header, 0));
                if (length < 2 || length > MaximumFrame || Interlocked.Increment(ref queuedInbound) > 128)
                    throw new IOException("Invalid frame.");
                var content = new byte[length];
                ReadExact(stream, content);
                inbound.Enqueue(new UTF8Encoding(false, true).GetString(content));
            }
        }

        private static void ReadExact(Stream stream, byte[] bytes)
        {
            int offset = 0;
            while (offset < bytes.Length)
            {
                int count = stream.Read(bytes, offset, bytes.Length - offset);
                if (count == 0) throw new EndOfStreamException();
                offset += count;
            }
        }

        private void WriteFrames(Stream stream)
        {
            try
            {
                foreach (string json in outbound.GetConsumingEnumerable())
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(json);
                    if (bytes.Length > MaximumFrame) throw new IOException("Frame too large.");
                    byte[] header = BitConverter.GetBytes(IPAddress.HostToNetworkOrder(bytes.Length));
                    stream.Write(header, 0, header.Length);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush();
                }
            }
            catch (Exception) { Stop("The server connection was interrupted."); }
        }

        public void Send(SessionMessage value)
        {
            if (Dead) return;
            try { if (!outbound.TryAdd(JsonUtility.ToJson(value))) Stop("The network connection could not keep up."); }
            catch (InvalidOperationException) { }
        }

        public void Pump()
        {
            for (int i = 0; i < 48 && inbound.TryDequeue(out string json); i++)
            {
                Interlocked.Decrement(ref queuedInbound);
                SessionMessage frame;
                try { frame = JsonUtility.FromJson<SessionMessage>(json); }
                catch (ArgumentException) { Stop("Invalid message received."); return; }
                if (frame == null) { Stop("Invalid message received."); return; }
                Received?.Invoke(frame);
            }
            string message = Interlocked.Exchange(ref reason, null);
            if (message != null) Closed?.Invoke(message);
        }

        private void Stop(string message)
        {
            if (Interlocked.Exchange(ref stopped, 1) != 0) return;
            reason = message;
            outbound.CompleteAdding();
            client.Close();
        }

        public void Dispose() => Stop("Connection closed.");
    }
}
