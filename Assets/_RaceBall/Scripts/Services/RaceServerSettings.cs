using System;
using System.Globalization;
using System.Linq;
using System.Net;
using UnityEngine;

namespace RaceBall.StageThree
{
    internal static class RaceServerSettings
    {
        private const string EndpointKey = "RaceBall.ServerEndpoint";
        private const string PinKey = "RaceBall.ServerFingerprint";

        internal static bool FromEnvironment => RaceEnvironment.Read("RACE_BALL_ENDPOINT").Length > 0
            || RaceEnvironment.Read("RACE_BALL_SERVER_SHA256").Length > 0;

        internal static string Endpoint => FromEnvironment
            ? RaceEnvironment.Read("RACE_BALL_ENDPOINT") : PlayerPrefs.GetString(EndpointKey);
        internal static string Fingerprint => FromEnvironment
            ? RaceEnvironment.Read("RACE_BALL_SERVER_SHA256") : PlayerPrefs.GetString(PinKey);

        internal static bool TryParse(string endpoint, string fingerprint, out string host, out int port, out string pin)
        {
            endpoint = endpoint.Trim();
            host = "";
            port = 0;
            pin = fingerprint.Trim().Replace(":", "").Replace("-", "");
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

        internal static bool Save(string address, string fingerprint, out string error)
        {
            error = "";
            if (FromEnvironment)
            {
                error = "This installation uses the server settings from its environment.";
                return false;
            }
            if (!TryParse(address, fingerprint, out _, out _, out string pin))
            {
                error = "Enter a host and port, and a 64-digit SHA-256 certificate fingerprint.";
                return false;
            }
            PlayerPrefs.SetString(EndpointKey, address.Trim());
            PlayerPrefs.SetString(PinKey, pin);
            PlayerPrefs.Save();
            return true;
        }
    }
}
