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
        internal static void CheckEntryAndServer()
        {
            string first = EditorBuildSettings.scenes.First(scene => scene.enabled).path;
            Require(first == "Assets/_RaceBall/Scenes/Menus/TitleScreen.unity", "Title Screen is first in the player build");
            string pin = new('A', 64);
            Require(RaceServerSettings.TryParse("race.example:27777", pin, out string host, out int port, out _)
                && host == "race.example" && port == 27777, "server form accepts endpoint and certificate pin");
            Require(RaceServerSettings.TryParse("[::1]:27777", pin, out host, out _, out _) && host == "::1",
                "server form accepts bracketed IPv6");
            Require(!RaceServerSettings.TryParse("https://race.example:27777", pin, out _, out _, out _)
                && !RaceServerSettings.TryParse("race.example:27777", "wrong", out _, out _, out _)
                && !RaceServerSettings.TryParse("race.example:65536", pin, out _, out _, out _), "server form rejects unsupported transport and invalid settings");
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
