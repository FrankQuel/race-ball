using System;
using System.Collections.Generic;
using System.Linq;
using RaceBall.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RaceBall.StageThree.Editor
{
    internal static class CircuitCorrections
    {
        private const string Root = "Assets/_RaceBall/";
        private const int Road = 1 << 6;
        private const float SampleSpacing = .35f;

        public static void Apply()
        {
            for (int index = 0; index < 4; index++)
            {
                string name = $"Track{index + 1:00}";
                var scene = EditorSceneManager.OpenScene($"{Root}Scenes/Tracks/{name}.unity");
                var route = Object.FindAnyObjectByType<TrackRoute>();
                var race = Object.FindAnyObjectByType<TrackRace>();
                Transform architecture = route.transform.Find("Circuit architecture and landmarks");
                Transform deck = route.transform.Find("Refined track surface/Rounded driving deck");
                string asset = index == 0 ? $"{Root}Art/Models/Circuit Refinement/{name} geometry.asset"
                    : $"{Root}Art/Models/Circuit Redesign/{name} driving surface.asset";
                if (architecture.Find("Race gate markings") != null) continue;

                Transform infill = deck != null ? deck.Find("Legacy approaches") : null;
                int removed = infill != null ? infill.childCount : 0;
                if (infill != null) RemoveGenerated(infill, asset);
                var palette = CircuitSetDress.Palette(index);
                if (index > 0)
                {
                    var road = route.waypoints.Zip(route.waypoints.Skip(1), (a,b) => (a,b)).ToArray();
                    foreach (Transform sector in architecture.Cast<Transform>()
                        .Where(item => item.name.StartsWith("Sector ", StringComparison.Ordinal)).ToArray())
                        RemoveGenerated(sector, asset);
                    new CircuitSetDress(index, route, road, palette, asset).ReplaceDistricts(architecture);
                    CircuitRedesign.RelocateLegacyScenery(route, road, name, index + 1);
                    if (index == 1)
                    {
                        foreach (Transform ring in Object.FindObjectsByType<Transform>()
                            .Where(item => item.name == "Energy Ring" && item.GetComponentInChildren<Collider>() == null))
                            ring.gameObject.SetActive(false);
                    }
                }

                Physics.SyncTransforms();
                AlignStart(route, race, architecture);
                var marking = new GameObject("Race gate markings").transform;
                marking.SetParent(architecture, false);
                var gates = Object.FindObjectsByType<TrackGate>().OrderBy(gate => gate.CheckpointIndex)
                    .ThenBy(gate => gate.name).ToArray();
                foreach (TrackGate gate in gates)
                    AlignGate(route, gate, marking, architecture, asset, palette);
                Physics.SyncTransforms();
                Check(route, race, gates);
                EditorUtility.SetDirty(route);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException($"Could not save {name}.");
                Debug.Log($"RACE BALL CORRECTIONS {name}: removed {removed} added road objects and verified {gates.Length} gate placements.");
            }
            AssetDatabase.SaveAssets();
            RaceBallEntry.Restore();
        }

        public static void CenterStarts()
        {
            foreach (int index in new[] { 0, 2 })
            {
                string name = $"Track{index + 1:00}";
                var scene = EditorSceneManager.OpenScene($"{Root}Scenes/Tracks/{name}.unity");
                var route = Object.FindAnyObjectByType<TrackRoute>();
                var race = Object.FindAnyObjectByType<TrackRace>();
                Transform architecture = route.transform.Find("Circuit architecture and landmarks");
                Transform grid = architecture.Find("Starting platform");
                Transform oldArch = architecture.Find("Start gantry");
                string asset = index == 0 ? $"{Root}Art/Models/Circuit Refinement/{name} geometry.asset"
                    : $"{Root}Art/Models/Circuit Redesign/{name} driving surface.asset";
                Vector3 oldGridPosition = grid.position;
                Vector3 oldArchPosition = oldArch.position;
                Vector3 oldDirection = route.startForward;
                grid.GetComponent<BoxCollider>().enabled = false;
                Physics.SyncTransforms();

                Vector3 center = MeasureStartSection(oldGridPosition, oldDirection, out _);
                Vector3 gridDirection = MeasureStartDirection(center, oldDirection);
                center = MeasureStartSection(center, gridDirection, out _);
                Vector3 arch = MeasureStartSection(oldArchPosition, gridDirection, out _);
                Vector3 archDirection = MeasureStartDirection(arch, gridDirection);
                arch = MeasureStartSection(arch, archDirection, out float roadWidth);

                RemoveGenerated(grid, asset);
                RemoveGenerated(oldArch, asset);
                var dress = new CircuitSetDress(index, route, Array.Empty<(Vector3, Vector3)>(),
                    CircuitSetDress.Palette(index), asset);
                route.startForward = gridDirection;
                dress.BuildMeasuredStart(architecture, center, gridDirection, arch, archDirection, roadWidth + 1.45f);

                // These two original frames only marked the starting line. The centered gantry now marks it.
                foreach (GameObject root in scene.GetRootGameObjects().Where(root => root.name == "Start Gate"))
                foreach (Renderer frame in root.GetComponentsInChildren<Renderer>())
                    frame.enabled = false;

                Physics.SyncTransforms();
                race.Player.transform.position = route.Spawn(race.Player.transform.position, 0, 1);
                route.waypoints[0] = race.Player.transform.position;
                route.checkpoints[0] = race.Player.transform.position;
                CheckCenteredStart(route, race);
                EditorUtility.SetDirty(route);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException($"Could not save {name}.");
                AssetDatabase.SaveAssets();
                Debug.Log($"RACE BALL START {name}: grid moved {Vector3.Distance(center, oldGridPosition):F2} m, "
                    + $"heading corrected {Vector3.Angle(gridDirection, oldDirection):F1} degrees, "
                    + $"portal moved {Vector3.Distance(arch, oldArchPosition):F2} m across a {roadWidth:F1} m roadway.");
            }
            RaceBallEntry.Restore();
        }

        private static Vector3 MeasureStartSection(Vector3 origin, Vector3 forward, out float width)
        {
            Vector3 side = Vector3.Cross(Vector3.up, forward).normalized;
            if (!FindSection(origin, side, 22f, out Vector3 center, out width, out _, out _) || width < 7.3f)
                throw new InvalidOperationException($"No continuous start lane near {origin}.");
            return center;
        }

        private static Vector3 MeasureStartDirection(Vector3 center, Vector3 guess)
        {
            Vector3 forward = Vector3.ProjectOnPlane(guess, Vector3.up).normalized;
            for (int pass = 0; pass < 3; pass++)
            {
                Vector3 front = MeasureStartSection(center + forward * 1.9f, forward, out _);
                Vector3 back = MeasureStartSection(center - forward * 1.9f, forward, out _);
                forward = Vector3.ProjectOnPlane(front - back, Vector3.up).normalized;
            }
            return forward;
        }

        internal static void CheckCenteredStart(TrackRoute route, TrackRace race)
        {
            var architecture = route.transform.Find("Circuit architecture and landmarks");
            Transform grid = architecture.Find("Starting platform");
            Transform arch = architecture.Find("Start gantry");
            Vector3 archForward = arch.GetComponentInChildren<TextMesh>().transform.forward;
            var deck = grid.GetComponent<BoxCollider>();
            deck.enabled = false;
            Physics.SyncTransforms();
            try
            {
                Vector3 measuredGrid = MeasureStartSection(grid.position, grid.forward, out _);
                Vector3 measuredArch = MeasureStartSection(arch.position, archForward, out _);
                if (Vector3.ProjectOnPlane(grid.position - measuredGrid, Vector3.up).magnitude > .24f
                    || Vector3.ProjectOnPlane(arch.position - measuredArch, Vector3.up).magnitude > .24f
                    || Vector3.Angle(grid.forward, route.startForward) > .1f
                    || Vector3.ProjectOnPlane(race.Player.transform.position - grid.position, Vector3.up).magnitude > .05f)
                    throw new InvalidOperationException($"{route.gameObject.scene.name}: the start objects are off the measured lane center.");
            }
            finally
            {
                deck.enabled = true;
                Physics.SyncTransforms();
            }
        }

        private static void RemoveGenerated(Transform item, string asset)
        {
            var meshes = item.GetComponentsInChildren<MeshFilter>()
                .Select(filter => filter.sharedMesh).Where(mesh => mesh != null && AssetDatabase.IsSubAsset(mesh)
                    && AssetDatabase.GetAssetPath(mesh) == asset).Distinct().ToArray();
            Object.DestroyImmediate(item.gameObject);
            foreach (Mesh mesh in meshes)
            {
                AssetDatabase.RemoveObjectFromAsset(mesh);
                Object.DestroyImmediate(mesh);
            }
        }

        private static bool FindFloor(Vector3 expected, out RaycastHit floor)
        {
            floor = default;
            float distance = 5f;
            foreach (var hit in Physics.RaycastAll(expected + Vector3.up * 5f, Vector3.down, 10f,
                Road, QueryTriggerInteraction.Ignore))
            {
                float error = Mathf.Abs(hit.point.y - expected.y);
                if (hit.normal.y < .55f || hit.rigidbody != null || error >= distance) continue;
                floor = hit;
                distance = error;
            }
            return distance < 5f;
        }

        private static void AlignStart(TrackRoute route, TrackRace race, Transform architecture)
        {
            Transform grid = architecture.Find("Starting platform");
            Vector3 center = grid.position;
            Vector3 forward = Vector3.ProjectOnPlane(route.startForward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            var gridCollider = grid.GetComponent<BoxCollider>();
            gridCollider.enabled = false;
            bool found = false;
            float bestCost = float.PositiveInfinity;
            Vector3 aligned = center;
            foreach (float across in new[] {0f, -.35f, .35f, -.7f, .7f, -1.05f, 1.05f})
            foreach (float along in new[] {0f, -.5f, .5f, -1f, 1f, -1.5f, 1.5f})
            {
                Vector3 candidate = center + right * across + forward * along;
                if (!FindFloor(candidate, out var middle) || !FindFloor(candidate + right * 1.85f, out var left)
                    || !FindFloor(candidate - right * 1.85f, out var other)) continue;
                float heightRange = Mathf.Max(middle.point.y, left.point.y, other.point.y)
                    - Mathf.Min(middle.point.y, left.point.y, other.point.y);
                float cost = Mathf.Abs(across) + Mathf.Abs(along) + heightRange * 4f;
                if (cost >= bestCost) continue;
                bestCost = cost;
                aligned = middle.point;
                found = true;
            }
            gridCollider.enabled = true;
            if (!found) throw new InvalidOperationException($"No road under the starting grid in {route.gameObject.scene.name}.");
            Vector3 delta = aligned - grid.position;
            grid.position = aligned;
            architecture.Find("Start gantry").position += delta;
            Physics.SyncTransforms();
            race.Player.transform.position = route.Spawn(race.Player.transform.position, 0, 1);
            EditorUtility.SetDirty(race.Player.transform);
            route.waypoints[0] = race.Player.transform.position;
            route.checkpoints[0] = race.Player.transform.position;
        }

        private static void AlignGate(TrackRoute route, TrackGate gate, Transform markings,
            Transform architecture, string asset, Material[] palette)
        {
            var trigger = gate.GetComponent<BoxCollider>();
            bool finish = gate.CheckpointIndex == 0;
            bool branch = gate.name.StartsWith("Shortcut ", StringComparison.Ordinal);
            Vector3 old = gate.transform.position;
            Vector3 tangent = Vector3.ProjectOnPlane(gate.transform.forward, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, tangent);
            Vector3 position = old;
            float width = 0;
            float floorMin = old.y, floorMax = old.y;
            foreach (float step in new[] {0f, -.5f, .5f, -1f, 1f, -2f, 2f, -3f, 3f})
            {
                Vector3 center = old + tangent * step;
                if (!FindSection(center, side, branch ? 4.5f : 11.2f, out var section, out float span,
                    out float low, out float high)) continue;
                if (span < (branch ? 1.35f : 2f)) continue;
                position = section;
                width = span;
                floorMin = low;
                floorMax = high;
                break;
            }
            if (width == 0)
                throw new InvalidOperationException($"{route.gameObject.scene.name} {gate.name} has no driving surface near {old}.");

            gate.transform.position = position;
            Vector3 scale = gate.transform.lossyScale;
            scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            float top = floorMax + (finish ? 6.1f : 5.2f);
            float bottom = floorMin - .7f;
            trigger.center = new Vector3(0, ((top + bottom) * .5f - position.y) / scale.y, 0);
            trigger.size = new Vector3((width + .9f) / scale.x, (top - bottom) / scale.y, (finish ? 4.6f : 3.9f) / scale.z);
            if (!branch) route.checkpoints[finish ? route.checkpoints.Length - 1 : gate.CheckpointIndex] = position;
            if (finish)
                architecture.Find("Finish gantry").position += position - old;
            else
                AlignRespawn(gate, position, tangent);

            if (branch) return;
            AddMarking(gate.name, position, side, tangent, width, finish, markings, asset, palette);
            if (gate.TryGetComponent(out MeshRenderer original)) original.enabled = false;
            if (gate.transform.parent != null && !gate.transform.parent.IsChildOf(route.transform))
            {
                Transform legacyStripe = gate.transform.parent.Find("Gate Line");
                if (legacyStripe != null && legacyStripe != gate.transform) legacyStripe.gameObject.SetActive(false);
            }
        }

        private static void AlignRespawn(TrackGate gate, Vector3 center, Vector3 tangent)
        {
            var data = new SerializedObject(gate);
            var spawn = data.FindProperty("respawnPoint").objectReferenceValue as Transform;
            if (spawn == null) return;
            Vector3 target = center + tangent * 2.25f;
            if (FindFloor(target, out var floor) || FindFloor(center, out floor))
                spawn.position = floor.point + Vector3.up * .57f;
        }

        private static bool FindSection(Vector3 center, Vector3 side, float extent, out Vector3 at,
            out float width, out float floorMin, out float floorMax)
        {
            var samples = new List<Vector3?>();
            int radius = Mathf.FloorToInt(extent / SampleSpacing);
            int closest = -1;
            for (int i = -radius; i <= radius; i++)
            {
                bool found = FindFloor(center + side * (i * SampleSpacing), out var hit);
                samples.Add(found ? hit.point : null);
                if (found && (closest < 0 || Mathf.Abs(i) < Mathf.Abs(closest - radius))) closest = i + radius;
            }

            at = center;
            width = 0;
            floorMin = floorMax = 0;
            if (closest < 0 || Mathf.Abs(closest - radius) > 8) return false;
            int left = closest, right = closest;
            while (left > 0 && samples[left - 1].HasValue &&
                Mathf.Abs(samples[left - 1].Value.y - samples[left].Value.y) < .7f) left--;
            while (right + 1 < samples.Count && samples[right + 1].HasValue &&
                Mathf.Abs(samples[right + 1].Value.y - samples[right].Value.y) < .7f) right++;
            var floor = samples.GetRange(left, right - left + 1).Select(sample => sample.Value).ToArray();
            at = (floor[0] + floor[^1]) * .5f;
            width = (right - left) * SampleSpacing;
            floorMin = floor.Min(sample => sample.y);
            floorMax = floor.Max(sample => sample.y);
            return true;
        }

        private static void AddMarking(string name, Vector3 center, Vector3 side, Vector3 tangent,
            float width, bool finish, Transform parent, string asset, Material[] palette)
        {
            var mesh = new CircuitMesh(center, palette.Length);
            int count = Mathf.Max(3, Mathf.RoundToInt((width - .25f) / (finish ? .55f : .42f)));
            float half = (width - .25f) * .5f;
            int quads = 0;
            for (int row = 0; row < (finish ? 2 : 1); row++)
            for (int column = 0; column < count; column++)
            {
                if (!finish && column % 2 != 0) continue;
                float a = Mathf.Lerp(-half, half, (float)column / count);
                float b = Mathf.Lerp(-half, half, (float)(column + 1) / count);
                float near = finish ? (row - 1) * .45f : -.115f;
                float far = finish ? row * .45f : .115f;
                if (!FindFloor(center + side * a + tangent * near, out var p0)
                    || !FindFloor(center + side * a + tangent * far, out var p1)
                    || !FindFloor(center + side * b + tangent * far, out var p2)
                    || !FindFloor(center + side * b + tangent * near, out var p3)) continue;
                Vector3 lift = Vector3.up * .036f;
                mesh.Quad(finish ? ((column + row) % 2 == 0 ? 3 : 1) : 2,
                    p0.point + lift, p1.point + lift, p2.point + lift, p3.point + lift);
                quads++;
            }
            if (quads == 0) return;
            mesh.Save("Line · " + name, parent, asset, palette)
                .GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        internal static void Check(TrackRoute route, TrackRace race, TrackGate[] gates)
        {
            foreach (var gate in gates)
            {
                var trigger = gate.GetComponent<BoxCollider>();
                Vector3 side = Vector3.ProjectOnPlane(gate.transform.right, Vector3.up).normalized;
                for (int i = -1; i <= 1; i++)
                {
                    float shift = trigger.size.x * Mathf.Abs(gate.transform.lossyScale.x) * .30f;
                    if (!FindFloor(gate.transform.position + side * (i * shift), out var road)) continue;
                    if (!trigger.bounds.Contains(road.point + Vector3.up * .5f) ||
                        !trigger.bounds.Contains(road.point + Vector3.up * 3f))
                        throw new InvalidOperationException($"{route.gameObject.scene.name}: {gate.name} misses the road at {road.point}.");
                }
            }
            for (int count = 1; count <= 3; count++)
            for (int slot = 0; slot < count; slot++)
            {
                Vector3 start = route.Spawn(race.Player.transform.position, slot, count);
                if (!FindFloor(start, out var floor) || Mathf.Abs(start.y - floor.point.y - .54f) > .11f)
                    throw new InvalidOperationException($"{route.gameObject.scene.name}: starting slot {slot + 1}/{count} has no aligned road.");
            }
        }
    }
}
