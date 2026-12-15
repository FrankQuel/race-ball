using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RaceBall.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace RaceBall.StageThree.Editor
{
    internal static class PhaseFourAudit
    {
        [Serializable]
        private sealed class DriverPath
        {
            public Vector3[] points;
            public bool[] jumpAfter;
        }

        public static void Baseline() => Capture("before");
        public static void Review() => Capture("after");

        public static void CompareCyberCenterline()
        {
            string baseline = Path.Combine(Path.GetTempPath(), "RaceBall4", "baseline-scenes", "Track02.unity");
            if (!File.Exists(baseline)) throw new FileNotFoundException("Phase 3 scene copy is required.", baseline);
            string clone = $"Assets/_RaceBall/Editor/ReviewBaseline-{Guid.NewGuid():N}.unity";
            try
            {
                File.Copy(baseline, clone);
                AssetDatabase.ImportAsset(clone, ImportAssetOptions.ForceSynchronousImport);
                EditorSceneManager.OpenScene(clone);
                bool[] original = ScanCenterline(out _);
                EditorSceneManager.OpenScene("Assets/_RaceBall/Scenes/Tracks/Track02.unity");
                bool[] refined = ScanCenterline(out Vector3[] samples);
                for (int i = 0; i < original.Length; i++)
                    if (original[i] && !refined[i])
                        Debug.Log($"RACEBALL4 Cyber changed centerline probe {i}/600 at {samples[i]:F3}.");
            }
            finally
            {
                EditorSceneManager.OpenScene("Assets/_RaceBall/Scenes/Menus/MainMenu.unity");
                AssetDatabase.DeleteAsset(clone);
            }
        }

        private static bool[] ScanCenterline(out Vector3[] samples)
        {
            var points = Object.FindAnyObjectByType<TrackRoute>().waypoints;
            var lengths = new float[points.Length];
            for (int i = 1; i < points.Length; i++) lengths[i] = lengths[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            samples = new Vector3[601];
            var covered = new bool[samples.Length];
            Physics.SyncTransforms();
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = Sample(points, lengths, i / 600f, out _);
                covered[i] = Physics.Raycast(samples[i] + Vector3.up * 1.25f, Vector3.down, 4.5f, 1 << 6, QueryTriggerInteraction.Ignore);
            }
            return covered;
        }

        private static void Capture(string stage)
        {
            string directory = Environment.GetEnvironmentVariable("RACEBALL_REVIEW_PATH");
            if (string.IsNullOrEmpty(directory)) directory = Path.Combine(Path.GetTempPath(), "RaceBall4");
            directory = Path.Combine(directory, stage);
            Directory.CreateDirectory(directory);
            for (int i = 1; i <= 4; i++)
            {
                string track = $"Track{i:00}";
                EditorSceneManager.OpenScene("Assets/_RaceBall/Scenes/Tracks/" + track + ".unity");
                var route = Object.FindAnyObjectByType<TrackRoute>();
                var camera = new GameObject("Route review camera", typeof(Camera)).GetComponent<Camera>();
                if (Camera.main != null && Camera.main != camera) camera.CopyFrom(Camera.main);
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.fieldOfView = 60f;
                camera.nearClipPlane = .12f;
                camera.farClipPlane = 3400;
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
                Physics.SyncTransforms();

                Vector3[] points = route.waypoints;
                float[] distance = new float[points.Length];
                for (int p = 1; p < points.Length; p++)
                    distance[p] = distance[p - 1] + Vector3.Distance(points[p], points[p - 1]);

                string prefix = Path.Combine(directory, track);
                foreach (float fraction in new[] { 0f, .10f, .25f, .40f, .50f, .65f, .75f, .90f, 1f })
                {
                    Vector3 center = Sample(points, distance, fraction, out Vector3 forward);
                    bool portal = fraction is 0 or 1;
                    Perspective(camera, center - forward * (portal ? 17 : 7) + Vector3.up * (portal ? 6 : 4.5f),
                        center + (portal ? Vector3.up * 3 : forward * 17),
                        $"{prefix}-{Mathf.RoundToInt(fraction * 100):000}.png");
                }
                var routeBounds = new Bounds(points[0], Vector3.zero);
                foreach (Vector3 point in points) routeBounds.Encapsulate(point);
                var midpoint = routeBounds.center;
                bool fog = RenderSettings.fog;
                RenderSettings.fog = false;
                camera.orthographic = true;
                camera.orthographicSize = Mathf.Max(routeBounds.extents.z, routeBounds.extents.x / 1.75f) + 65;
                Perspective(camera, midpoint + Vector3.up * 1650, midpoint + Vector3.forward * .01f, prefix + "-top.png");
                camera.orthographicSize *= .88f;
                Perspective(camera, midpoint + Vector3.up * 390 + Vector3.right * 1320,
                    midpoint, prefix + "-side.png");
                camera.orthographic = false;
                RenderSettings.fog = fog;

                foreach (var gate in route.GetComponentsInChildren<TrackGate>().Where(g => g.name.StartsWith("Shortcut checkpoint")))
                {
                    var center = gate.transform.position;
                    var forward = gate.transform.forward;
                    Perspective(camera, center - forward * 37 + Vector3.up * 21 + gate.transform.right * 10,
                        center + forward * 10, prefix + "-branch-" + gate.CheckpointIndex + ".png");
                }

                int unsupported = 0;
                int samples = 600;
                for (int p = 0; p <= samples; p++)
                {
                    Vector3 point = Sample(points, distance, (float)p / samples, out _);
                    if (!Physics.Raycast(point + Vector3.up * 1.25f, Vector3.down, 4.5f, 1 << 6, QueryTriggerInteraction.Ignore))
                        unsupported++;
                }
                int markers = Object.FindObjectsByType<TextMesh>().Count(t => t.text.Contains("SHORTCUT", StringComparison.OrdinalIgnoreCase));
                int deckCount = route.GetComponentsInChildren<MeshCollider>().Count(m => m.gameObject.layer == 6);
                int scenery = route.GetComponentsInChildren<Renderer>().Count();
                Debug.Log($"RACEBALL4 {stage} {track} {distance[^1]:F0}m; {samples + 1} centerline samples, {unsupported} without nearby ground (includes jumps); {markers} shortcut labels; {deckCount} mesh colliders; {scenery} renderers.");
                if (stage == "after")
                {
                    InspectBarrierSweeps(route, track);
                    WriteDrivingProbe(Path.GetDirectoryName(directory), track, points);
                }
                Object.DestroyImmediate(camera.gameObject);
            }
            EditorSceneManager.OpenScene("Assets/_RaceBall/Scenes/Menus/MainMenu.unity");
        }

        private static void WriteDrivingProbe(string reviewPath, string track, Vector3[] points)
        {
            var jump = new bool[points.Length - 1];
            for (int i = 0; i < jump.Length; i++)
            {
                Vector3 middle = Vector3.Lerp(points[i], points[i + 1], .5f) + Vector3.up * 1.6f;
                jump[i] = !Physics.Raycast(middle, Vector3.down, 3.6f, 1 << 6, QueryTriggerInteraction.Ignore);
            }
            string path = Path.Combine(reviewPath, "DriverPaths");
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, track + ".json"), JsonUtility.ToJson(new DriverPath { points = points, jumpAfter = jump }));
        }

        private static void InspectBarrierSweeps(TrackRoute route, string track)
        {
            int barriers = 0, poses = 0, intrusions = 0;
            foreach (var mover in route.GetComponentsInChildren<TrackMover>().Where(m => m.name == "Synchronized obstacle"))
            {
                var arm = mover.transform.Find("Hazard collision");
                var size = arm.GetComponent<BoxCollider>().size;
                Vector3 half = Vector3.Scale(size, arm.lossyScale) * .5f;
                var serialized = new SerializedObject(mover);
                Vector3 travel = serialized.FindProperty("travel").vector3Value;
                float period = serialized.FindProperty("periodSeconds").floatValue;
                float spin = serialized.FindProperty("spinDegreesPerSecond").floatValue;
                float swing = serialized.FindProperty("swingDegrees").floatValue;
                barriers++;
                for (int step = 0; step < 26; step++)
                {
                    float time = step / 25f * period;
                    float wave = Mathf.Sin(time * Mathf.PI * 2 / period);
                    Quaternion orientation = mover.transform.rotation * Quaternion.Euler(swing * wave, spin * time, 0);
                    Vector3 center = mover.transform.position + travel * wave;
                    bool penetrates = false;
                    for (int x = -1; x <= 1; x += 2)
                    for (int z = -1; z <= 1; z += 2)
                    for (int y = -1; y <= 1; y += 2)
                    {
                        Vector3 point = center + orientation * new Vector3(x * half.x, y * half.y, z * half.z);
                        foreach (var hit in Physics.RaycastAll(point + Vector3.up * .75f, Vector3.down, 1.9f,
                            1 << 6, QueryTriggerInteraction.Ignore))
                        {
                            if (hit.rigidbody == null && hit.normal.y > .65f && hit.point.y > point.y + .025f)
                                penetrates = true;
                        }
                    }
                    poses++;
                    if (penetrates) intrusions++;
                }
            }
            Debug.Log($"RACEBALL4 {track} sweep: {barriers} moving arms, {poses} sampled poses, {intrusions} with a corner under a nearby driving surface.");
        }

        private static Vector3 Sample(Vector3[] points, float[] distance, float fraction, out Vector3 forward)
        {
            float target = distance[^1] * fraction;
            int index = 0;
            while (index < points.Length - 2 && distance[index + 1] < target) index++;
            Vector3 delta = points[index + 1] - points[index];
            forward = Vector3.ProjectOnPlane(delta, Vector3.up).normalized;
            if (forward == Vector3.zero) forward = Vector3.forward;
            return Vector3.Lerp(points[index], points[index + 1],
                Mathf.InverseLerp(distance[index], distance[index + 1], target));
        }

        private static void Perspective(Camera camera, Vector3 at, Vector3 look, string filename)
        {
            camera.transform.SetPositionAndRotation(at, Quaternion.LookRotation((look - at).normalized));
            var surface = RenderTexture.GetTemporary(768, 432, 24, RenderTextureFormat.ARGB32);
            var old = RenderTexture.active;
            camera.targetTexture = surface;
            camera.Render();
            RenderTexture.active = surface;
            var rgb = new Texture2D(768, 432, TextureFormat.RGB24, false);
            rgb.ReadPixels(new Rect(0, 0, 768, 432), 0, 0);
            rgb.Apply();
            File.WriteAllBytes(filename, rgb.EncodeToPNG());
            Object.DestroyImmediate(rgb);
            camera.targetTexture = null;
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(surface);
        }
    }
}
