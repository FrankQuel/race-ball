using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using UnityEngine;

namespace RaceBall.StageThree
{
    /// <summary>Where the dedicated server is and which certificate its DTLS handshake must present.</summary>
    internal sealed class ServerTarget
    {
        public string Endpoint, Host, CertificatePem, ServerName, Fingerprint;
        public ushort Port;
    }

    internal static class RaceServerSettings
    {
        [Serializable]
        private sealed class Deployment
        {
            public string endpoint = "";
            public string certificateSha256 = "";
            public string certificate = "";
        }

        /// <summary>
        /// RACE_BALL_ENDPOINT + RACE_BALL_SERVER_CERTIFICATE (path to the PEM) override StreamingAssets/RaceBallServer.json,
        /// which New-ClientZip.ps1 writes for players. RACE_BALL_SERVER_SHA256 is an optional extra pin.
        /// </summary>
        internal static bool TryLoad(out ServerTarget target)
        {
            string endpoint = RaceEnvironment.Read("RACE_BALL_ENDPOINT");
            string fingerprint = RaceEnvironment.Read("RACE_BALL_SERVER_SHA256");
            string certificate = "";
            try
            {
                string certificatePath = RaceEnvironment.Read("RACE_BALL_SERVER_CERTIFICATE");
                if (certificatePath.Length > 0) certificate = File.ReadAllText(certificatePath);
                else if (endpoint.Length == 0)
                {
                    string path = Path.Combine(Application.streamingAssetsPath, "RaceBallServer.json");
                    if (File.Exists(path))
                    {
                        var deployment = JsonUtility.FromJson<Deployment>(File.ReadAllText(path));
                        endpoint = deployment?.endpoint ?? "";
                        fingerprint = deployment?.certificateSha256 ?? "";
                        certificate = deployment?.certificate ?? "";
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Debug.LogWarning("Could not read the Race Ball server configuration.");
            }
            return TryParse(endpoint, certificate, fingerprint, out target);
        }

        internal static bool TryParse(string endpoint, string certificatePem, string fingerprint, out ServerTarget target)
        {
            target = null;
            endpoint = (endpoint ?? "").Trim();
            int separator = endpoint.LastIndexOf(':');
            if (separator < 1 || !ushort.TryParse(endpoint[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out ushort port)
                || port == 0) return false;
            string address = endpoint[..separator];
            if (address.StartsWith("[", StringComparison.Ordinal) && address.EndsWith("]", StringComparison.Ordinal))
                address = address[1..^1];
            if (!IPAddress.TryParse(address, out _) && Uri.CheckHostName(address) != UriHostNameType.Dns) return false;
            if (!Pem.TryDecode(certificatePem, "CERTIFICATE", out byte[] der)) return false;

            string pin = (fingerprint ?? "").Trim().Replace(":", "").Replace("-", "");
            if (pin.Length > 0 && (pin.Length != 64 || pin.Any(c => !Uri.IsHexDigit(c))
                || !string.Equals(pin, Fingerprint(der), StringComparison.OrdinalIgnoreCase))) return false;

            string name;
            try
            {
                using var certificate = new X509Certificate2(der);
                name = certificate.GetNameInfo(X509NameType.SimpleName, false);
            }
            catch (CryptographicException) { return false; }
            if (string.IsNullOrWhiteSpace(name)) return false;

            target = new ServerTarget { Endpoint = endpoint, Host = address, Port = port, CertificatePem = Pem.Encode("CERTIFICATE", der),
                ServerName = name, Fingerprint = Fingerprint(der) };
            return true;
        }

        internal static string Fingerprint(byte[] der)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(der)).Replace("-", "");
        }
    }
}
