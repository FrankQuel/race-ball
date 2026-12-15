using System;
using System.Collections;
using System.IO;
using System.Linq;
using RaceBall.Gameplay;
using UnityEditor;
using UnityEngine;

namespace RaceBall.StageThree.Editor
{
    internal static class PhaseSixVerification
    {
        // Public test certificate only (no private key): CN=RaceBall-Test.
        private const string TestCertificate = "-----BEGIN CERTIFICATE-----\n" +
            "MIICDjCCAXegAwIBAgIUDKaeyyEozEAt5KnpFby//XuWg/QwDQYJKoZIhvcNAQEL\n" +
            "BQAwGDEWMBQGA1UEAwwNUmFjZUJhbGwtVGVzdDAgFw0yNjEyMTUyMDI2NTNaGA8y\n" +
            "MTI2MTEyMTIwMjY1M1owGDEWMBQGA1UEAwwNUmFjZUJhbGwtVGVzdDCBnzANBgkq\n" +
            "hkiG9w0BAQEFAAOBjQAwgYkCgYEAy6uyEJ1x0Ymab6kp32PA4eiJWpJQkhLndHux\n" +
            "75hO/KsSwfI0CwWpFyN0gbymbhHZu6gDCtQ8AoPZ4MdpK/ObJ/rGZRXSvp5m2zZQ\n" +
            "lGgj7IR9spKcYi5tzkCd/aLyeYtdDL0P1qsAcg7MbIKvKP3nVc9OXSlKD2KCge8P\n" +
            "22XrSs8CAwEAAaNTMFEwHQYDVR0OBBYEFBGttsUvhMzQuCYo4/ihEww466HMMB8G\n" +
            "A1UdIwQYMBaAFBGttsUvhMzQuCYo4/ihEww466HMMA8GA1UdEwEB/wQFMAMBAf8w\n" +
            "DQYJKoZIhvcNAQELBQADgYEAjItUoLB1FMNcIWASkmnNzLE70FPlvZGwTzqGLyuO\n" +
            "OWVSAgWDOwlaYPqWQimtWG7j4VaMyZOThAqMOc3pFVixcgVNdcHMLaPWnMUzPHrQ\n" +
            "lbN/HY7/0gBjZ0bE0XofE+gD8w7acKL2tq7as9y0UXaNlmeUO+Z3jfLKxCzwsrjO\n" +
            "5bo=\n-----END CERTIFICATE-----\n";
        private const string TestPin = "AB193004FCA3836516F86CCACF751C983EC5C7AAD05B36CB8AEFF88A2D6CA870";

        internal static void CheckEntryAndServer()
        {
            string first = EditorBuildSettings.scenes.First(scene => scene.enabled).path;
            Require(first == "Assets/_RaceBall/Scenes/Menus/TitleScreen.unity", "Title Screen is first in the player build");
            Require(RaceServerSettings.TryParse("race.example:27777", TestCertificate, "", out ServerTarget target)
                && target.Host == "race.example" && target.Port == 27777 && target.ServerName == "RaceBall-Test"
                && target.Fingerprint == TestPin, "server form accepts endpoint and DTLS certificate");
            Require(RaceServerSettings.TryParse("[::1]:27777", TestCertificate, TestPin.ToLowerInvariant(), out target) && target.Host == "::1",
                "server form accepts bracketed IPv6 and a matching certificate pin");
            Require(!RaceServerSettings.TryParse("https://race.example:27777", TestCertificate, "", out _)
                && !RaceServerSettings.TryParse("race.example:27777", "wrong", "", out _)
                && !RaceServerSettings.TryParse("race.example:27777", TestCertificate, new string('A', 64), out _)
                && !RaceServerSettings.TryParse("race.example:65536", TestCertificate, "", out _), "server form rejects unsupported transport and invalid settings");
            CheckNetcodePayloads();
        }

        private static void CheckNetcodePayloads()
        {
            var channel = Resources.Load<GameObject>("RaceBallSessionChannel");
            Require(channel != null && channel.GetComponent<Unity.Netcode.NetworkObject>()?.PrefabIdHash != 0
                && channel.GetComponent<RaceSessionChannel>() != null, "Netcode session channel prefab is registered with a stable hash");

            var room = new RaceRoom { code = "A1B2C3", id = "race", sessionId = "session", host = "a", ranked = true, track = 2, heat = 1,
                phase = SessionPhase.Racing, startsAt = 12.5, closesAt = 300, revision = 9, ReturnToCompetitiveLobby = true,
                players = new[]
                {
                    new RaceMember { id = "a", name = "Vega", skin = 3, slot = 0, ready = true, checkpoint = 4, vote = RematchVote.Accepted,
                        times = new[] { 61000, -2, -1, -2 }, position = new Vector3(1, 2, 3), rotation = Quaternion.Euler(0, 90, 0), segment = .5f },
                    new RaceMember { id = "b", name = "Apex", bot = true, connected = false, slot = 1 },
                } };
            using var writer = new Unity.Netcode.FastBufferWriter(1024, Unity.Collections.Allocator.Temp, 8192);
            writer.WriteValueSafe(new RoomUpdate { room = room, epoch = 42.25 });
            using var reader = new Unity.Netcode.FastBufferReader(writer, Unity.Collections.Allocator.Temp);
            reader.ReadValueSafe(out RoomUpdate copy);
            RaceRoom back = copy.room;
            RaceMember first = back.players[0];
            Require(copy.epoch == 42.25 && back.code == "A1B2C3" && back.RaceId == "race/1" && back.ranked && back.track == 2
                && back.phase == SessionPhase.Racing && back.startsAt == 12.5 && back.revision == 9 && back.ReturnToCompetitiveLobby
                && back.players.Length == 2 && first.name == "Vega" && first.times.SequenceEqual(new[] { 61000, -2, -1, -2 })
                && first.vote == RematchVote.Accepted && first.position == new Vector3(1, 2, 3) && first.segment == .5f
                && back.players[1].bot && !back.players[1].connected, "room state survives the Netcode binary serialization");

            byte[] hello = Wire.Hello("Vega", "token");
            Require(Wire.TryReadHello(hello, out ushort version, out string name, out string token) && version == SessionProtocol.Version
                && name == "Vega" && token == "token" && !Wire.TryReadHello(new byte[] { 1 }, out _, out _, out _),
                "connection approval payload carries version, name and identity token");
        }

        internal static void CheckRoad(TrackRoute route, int track)
        {
            if (track == 0) return;
            Transform surface = route.transform.Find("Refined track surface/Rounded driving deck");
            Require(surface != null, $"redesigned surface for track {track + 1}");
            var decks = surface.GetComponentsInChildren<MeshCollider>();
            Require(decks.Length > 20 && decks.All(deck => deck.sharedMesh == deck.GetComponent<MeshFilter>().sharedMesh
                && deck.gameObject.layer == 6), $"visible surfaces and collision use the same meshes on track {track + 1}");
            float length = route.waypoints.Zip(route.waypoints.Skip(1), Vector3.Distance).Sum();
            float[] baselines = { 1947, 1899, 2156, 2712 };
            Require(length >= baselines[track] * .97f, $"track {track + 1} preserves its route length ({length:F0} m)");
            float fallHeight = UnityEngine.Object.FindAnyObjectByType<TrackRace>().FallHeight;
            Require(fallHeight <= route.waypoints.Min(point => point.y) - 10f,
                $"track {track + 1} respawns only below the lowest driving sector");
            var shuttles = route.transform.Find("Transfer mechanisms").GetComponentsInChildren<TrackMover>();
            Require(shuttles.Length == new[] { 0, 0, 4, 3 }[track]
                && shuttles.All(mover => mover.IsShuttle && mover.GetComponent<Rigidbody>().isKinematic &&
                    mover.GetComponent<BoxCollider>().enabled), $"track {track + 1} moving deck count and physical geometry");
        }

        internal static IEnumerable CheckShuttleRide(OnlineGame game, int trackNumber)
        {
            var shuttle = UnityEngine.Object.FindObjectsByType<TrackMover>().FirstOrDefault(mover => mover.IsShuttle &&
                mover.name.StartsWith(trackNumber == 3 ? "Lift" : "Diagonal", StringComparison.Ordinal));
            Require(shuttle != null, $"representative shuttle exists on track {trackNumber}");
            var ball = UnityEngine.Object.FindObjectsByType<MarbleController>()
                .Single(controller => controller.name == "Race Ball · " + game.LocalPlayer.name);
            var collider = shuttle.GetComponent<BoxCollider>();
            Vector3 point = shuttle.transform.position;
            ball.RB.position = new Vector3(point.x, collider.bounds.max.y + .48f, point.z);
            ball.RB.linearVelocity = shuttle.SurfaceVelocity;
            ball.RB.angularVelocity = Vector3.zero;
            ball.transform.position = ball.RB.position;
            Physics.SyncTransforms();

            float start = Time.realtimeSinceStartup;
            while ((shuttle.transform.position - point).sqrMagnitude < 2.6f
                && Time.realtimeSinceStartup - start < 7f) yield return null;

            Vector3 platform = shuttle.transform.position;
            Vector3 passenger = ball.RB.position;
            Require((platform - point).sqrMagnitude >= 2.6f && Mathf.Abs(passenger.x - platform.x) < 2.3f
                && Mathf.Abs(passenger.z - platform.z) < 2.7f && passenger.y > collider.bounds.max.y
                && passenger.y < collider.bounds.max.y + 1.5f, $"an active marble rides the moving deck on track {trackNumber}");
            var network = UnityEngine.Object.FindAnyObjectByType<NetworkTrack>();
            Require(network.ObstacleSnapshot().Any(state => (state.position - platform).sqrMagnitude < .01f),
                $"moving deck pose appears in the authoritative snapshot on track {trackNumber}");
            ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetTempPath(), $"RaceBall6-Track{trackNumber:00}-ride.png"));
        }

        private static void Require(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            Debug.Log("RACEBALL6 PASS: " + label);
        }
    }
}
