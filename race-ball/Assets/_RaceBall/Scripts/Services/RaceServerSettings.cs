using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using UnityEngine;

namespace RaceBall.StageThree
{
    internal static class RaceServerSettings
    {
        [Serializable]
        private sealed class Deployment
        {
            public string endpoint = "";
            public string certificateSha256 = "";
        }

        internal static bool TryLoad(out string endpoint, out string host, out int port, out string pin)
        {
            endpoint = RaceEnvironment.Read("RACE_BALL_ENDPOINT");
            string fingerprint = RaceEnvironment.Read("RACE_BALL_SERVER_SHA256");
            if (endpoint.Length == 0 && fingerprint.Length == 0)
            {
                try
                {
                    string path = Path.Combine(Application.streamingAssetsPath, "RaceBallServer.json");
                    if (File.Exists(path))
                    {
                        var deployment = JsonUtility.FromJson<Deployment>(File.ReadAllText(path));
                        endpoint = deployment?.endpoint ?? "";
                        fingerprint = deployment?.certificateSha256 ?? "";
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    Debug.LogWarning("Could not read the Race Ball server configuration.");
                }
            }
            return TryParse(endpoint, fingerprint, out host, out port, out pin);
        }

        internal static bool TryParse(string endpoint, string fingerprint, out string host, out int port, out string pin)
        {
            endpoint = (endpoint ?? "").Trim();
            host = "";
            port = 0;
            pin = (fingerprint ?? "").Trim().Replace(":", "").Replace("-", "");
            int separator = endpoint.LastIndexOf(':');
            if (separator < 1 || !int.TryParse(endpoint[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out port)
                || port is < 1 or > 65535 || pin.Length != 64 || pin.Any(c => !Uri.IsHexDigit(c))) return false;
            string address = endpoint[..separator];
            if (address.StartsWith("[", StringComparison.Ordinal) && address.EndsWith("]", StringComparison.Ordinal))
                address = address[1..^1];
            if (!IPAddress.TryParse(address, out _) && Uri.CheckHostName(address) != UriHostNameType.Dns) return false;
            host = address;
            return true;
        }

    }
}
