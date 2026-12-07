using System;
using System.Collections.Generic;
using System.Linq;
using RaceBall.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RaceBall.StageThree.Editor
{
    internal static class CircuitRefinement
    {
        internal const string Root = "Assets/_RaceBall/";
        internal const string Geometry = Root + "Art/Models/Circuit Refinement";
        private const string SurfaceName = "Refined track surface";

        private readonly struct Segment
        {
            public readonly Vector3 A, B;
            public readonly float Width;
            public readonly bool Rails;

            public Segment(Vector3 a, Vector3 b, float width, bool rails)
            { A = a; B = b; Width = width; Rails = rails; }
        }

        private readonly struct Edge
        {
            public readonly Vector3 Center, Side;
            public Edge(Vector3 center, Vector3 side) { Center = center; Side = side; }
            public Vector3 At(float across, float height = 0) => Center + Side * across + Vector3.up * height;
        }

        public static void Apply()
        {
            if (!AssetDatabase.IsValidFolder(Geometry)) AssetDatabase.CreateFolder(Root + "Art/Models", "Circuit Refinement");
            for (int i = 0; i < 4; i++) Refine(i);
            EditorSceneManager.OpenScene(Root + "Scenes/Menus/MainMenu.unity");
            AssetDatabase.SaveAssets();
        }

        private static void Refine(int index)
        {
            string track = $"Track{index + 1:00}";
            var scene = EditorSceneManager.OpenScene(Root + "Scenes/Tracks/" + track + ".unity");
            var route = Object.FindAnyObjectByType<TrackRoute>();
            if (route.transform.Find(SurfaceName) != null) return;
            var palette = CircuitSetDress.Palette(index);
            string asset = $"{Geometry}/{track} geometry.asset";
            if (AssetDatabase.LoadMainAssetAtPath(asset) != null) AssetDatabase.DeleteAsset(asset);
            var main = new List<Segment>();
            var alternate = new List<Segment>();
            var replaced = new List<GameObject>();
            var children = route.transform.Cast<Transform>().ToArray();
            for (int i = 0; i < children.Length; i++)
            {
                Transform part = children[i];
                if (part.name != "Driveable deck") continue;
                bool rails = false, branch = false;
                for (int next = i + 1; next < children.Length; next++)
                {
                    Transform detail = children[next];
                    if (detail.name is not ("Illuminated border" or "Low guard rail")) break;
                    replaced.Add(detail.gameObject);
                    rails |= detail.name == "Low guard rail";
                    if (detail.name == "Illuminated border")
                        branch |= detail.GetComponent<MeshRenderer>().sharedMaterial.name.EndsWith("Shortcut", StringComparison.Ordinal);
                }
                Vector3 center = part.position + part.up * .34f;
                Vector3 extent = part.forward * ((part.localScale.z - .28f) * .5f);
                var segment = new Segment(center - extent, center + extent, part.localScale.x, rails);
                (branch ? alternate : main).Add(segment);
                replaced.Add(part.gameObject);
            }
            if (main.Count < 60 || alternate.Count != 4)
                throw new InvalidOperationException($"Unexpected phase 3 layout in {track}: {main.Count} road pieces and {alternate.Count} branch pieces.");

            var surface = new GameObject(SurfaceName).transform;
            surface.SetParent(route.transform, false);
            BuildRoad(main, surface, asset, palette, false);
            var branches = Chains(alternate).Select(branch => ShapeBranch(branch, main, index)).ToArray();
            foreach (var branch in branches) BuildRoad(branch, surface, asset, palette, true);

            foreach (Transform part in children)
            {
                if (part.name is "SHORTCUT" or "Shortcut signpost" or "Gate stripe" or "Gate beacon" or
                    "Tunnel arch roof" or "Tunnel upright" or "Suspended structure" or "Architectural light" or "Extension scenery")
                    replaced.Add(part.gameObject);
            }
            foreach (GameObject part in replaced) Object.DestroyImmediate(part);

            var race = Object.FindAnyObjectByType<TrackRace>();
            TrackGate finish = route.GetComponentsInChildren<TrackGate>().Single(g => g.CheckpointIndex == 0);
            Vector3 start = race.Player.transform.position;
            Physics.SyncTransforms();
            AdjustHazards(route, asset, palette);
            var dress = new CircuitSetDress(index, route, main.Concat(branches.SelectMany(branch => branch))
                .Select(s => (s.A, s.B)).ToArray(), palette, asset);
            dress.Build(start, finish);
            SetFog(index);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"RACEBALL4 {track}: {main.Count} mitered main sections, two recessed branch paths, {dress.Sectors} scenery sectors.");
        }

        private static List<List<Segment>> Chains(IReadOnlyList<Segment> segments)
        {
            var chains = new List<List<Segment>>();
            foreach (var segment in segments)
            {
                if (chains.Count == 0 || (chains[^1][^1].B - segment.A).sqrMagnitude > .025f)
                    chains.Add(new List<Segment>());
                chains[^1].Add(segment);
            }
            return chains;
        }

        private static List<Segment> ShapeBranch(List<Segment> path, List<Segment> main, int index)
        {
            Vector3 entry = path[0].A;
            Vector3 merge = path[^1].B;
            Vector3 direction = Vector3.ProjectOnPlane(merge - entry, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, direction);
            Segment nearestMain = main.OrderBy(s => (s.A - Vector3.Lerp(entry, merge, .35f)).sqrMagnitude).First();
            float away = Vector3.Dot(nearestMain.A - entry, side) > 0 ? -1f : 1f;
            Vector3 center = path[0].B;
            Vector3 Approach(float t) => Vector3.Lerp(entry, center, t);
            float length = Vector3.Distance(entry, center);
            float jumpHalf = (1.8f + index * .24f) / length * .5f;
            var landing = Approach(.66f + jumpHalf) + side * away * .7f;
            var takeoff = Approach(.66f - jumpHalf) + side * away * .7f;
            float width = path[0].Width - .24f;
            return new List<Segment>
            {
                new(entry - Vector3.up * .13f, Approach(.23f) + side * away * 1.0f - Vector3.up * .14f, width, false),
                new(Approach(.23f) + side * away - Vector3.up * .14f, takeoff, width, false),
                new(landing, center, width - .16f, false),
                new(center, Vector3.Lerp(center, merge, .77f) + side * away * .65f - Vector3.up * .13f, width, false),
                new(Vector3.Lerp(center, merge, .77f) + side * away * .65f - Vector3.up * .13f,
                    merge - Vector3.up * .13f, width, false)
            };
        }

        private static void BuildRoad(List<Segment> sections, Transform parent, string asset, Material[] palette, bool branch)
        {
            int id = parent.childCount;
            foreach (var chain in Chains(sections))
            {
                Edge[] corners = Corners(chain);
                const int piecesPerMesh = 8;
                for (int first = 0; first < chain.Count; first += piecesPerMesh)
                {
                    var surfaces = new CircuitMesh(corners[first].Center, palette.Length);
                    var lines = new CircuitMesh(corners[first].Center, palette.Length);
                    int last = Mathf.Min(chain.Count, first + piecesPerMesh);
                    for (int i = first; i < last; i++)
                        RoadSection(surfaces, lines, corners[i], corners[i + 1], chain[i].Rails, branch,
                            i == 0 || !chain[i - 1].Rails, i == chain.Count - 1 || !chain[i + 1].Rails,
                            i == 0, i == chain.Count - 1);
                    string name = branch ? $"Maintenance branch {id}" : $"Continuous deck {id}";
                    var road = surfaces.Save(name, parent, asset, palette);
                    road.layer = 6;
                    road.AddComponent<MeshCollider>().sharedMesh = road.GetComponent<MeshFilter>().sharedMesh;
                    lines.Save($"{name} · inlays", parent, asset, palette).GetComponent<MeshRenderer>().shadowCastingMode =
                        UnityEngine.Rendering.ShadowCastingMode.Off;
                    id++;
                }
            }
        }

        private static Edge[] Corners(List<Segment> chain)
        {
            var edges = new Edge[chain.Count + 1];
            Vector3 Right(Segment s) => Vector3.Cross(Vector3.up, s.B - s.A).normalized;
            edges[0] = new Edge(chain[0].A, Right(chain[0]) * (chain[0].Width * .5f));
            for (int i = 1; i < chain.Count; i++)
            {
                Segment previous = chain[i - 1];
                Segment next = chain[i];
                Vector3 oldSide = Right(previous), side = (oldSide + Right(next)).normalized;
                float correction = Mathf.Max(.75f, Vector3.Dot(side, oldSide));
                float width = (previous.Width + next.Width) * .25f / correction;
                edges[i] = new Edge((previous.B + next.A) * .5f, side * width);
            }
            edges[^1] = new Edge(chain[^1].B, Right(chain[^1]) * (chain[^1].Width * .5f));
            return edges;
        }

        private static void RoadSection(CircuitMesh surface, CircuitMesh lines, Edge a, Edge b, bool rails, bool branch,
            bool railStart, bool railEnd, bool starts, bool ends)
        {
            float length = Vector3.Distance(a.Center, b.Center);
            surface.Quad(0, a.At(-1), b.At(-1), b.At(1), a.At(1), a.Side.magnitude * 2, length);
            surface.Quad(1, a.At(1, -.68f), b.At(1, -.68f), b.At(-1, -.68f), a.At(-1, -.68f));
            surface.Quad(1, a.At(-1, -.68f), b.At(-1, -.68f), b.At(-1), a.At(-1));
            surface.Quad(1, a.At(1), b.At(1), b.At(1, -.68f), a.At(1, -.68f));
            if (starts) surface.Quad(1, a.At(-1, -.68f), a.At(-1), a.At(1), a.At(1, -.68f));
            if (ends) surface.Quad(1, b.At(-1), b.At(-1, -.68f), b.At(1, -.68f), b.At(1));

            for (int side = -1; side <= 1; side += 2)
            {
                if (rails)
                {
                    float low = side < 0 ? -.99f : .91f;
                    float high = side < 0 ? -.91f : .99f;
                    float aRise = railStart ? .11f : .3f, bRise = railEnd ? .11f : .3f;
                    surface.Prism(1, a.At(low, aRise), b.At(low, bRise), b.At(high, bRise), a.At(high, aRise),
                        a.At(low), b.At(low), b.At(high), a.At(high));
                    if (!branch) lines.Quad(3, a.At(low + .025f, aRise + .01f), b.At(low + .025f, bRise + .01f),
                        b.At(high - .025f, bRise + .01f), a.At(high - .025f, aRise + .01f));
                }
                else
                {
                    float low = side < 0 ? -.97f : .92f;
                    float high = side < 0 ? -.92f : .97f;
                    lines.Quad(branch ? 2 : 3, a.At(low, .014f), b.At(low, .014f), b.At(high, .014f), a.At(high, .014f));
                }
            }

            if (branch)
            {
                // Maintenance routes use recessed, unlit deck plates as their only visual cue.
                lines.Quad(2, a.At(-.61f, .013f), b.At(-.61f, .013f), b.At(-.54f, .013f), a.At(-.54f, .013f));
                return;
            }
            for (float setback = 1.2f; setback < length - 1.3f; setback += 4.35f)
            {
                float from = setback / length, to = Mathf.Min(setback + 1.32f, length - .1f) / length;
                Vector3 At(float across, float t) => Vector3.Lerp(a.At(across, .016f), b.At(across, .016f), t);
                lines.Quad(4, At(-.029f, from), At(-.029f, to), At(.029f, to), At(.029f, from));
            }
        }

        private static void AdjustHazards(TrackRoute route, string asset, Material[] palette)
        {
            int index = 0;
            foreach (TrackMover mover in route.GetComponentsInChildren<TrackMover>().Where(m => m.name == "Synchronized obstacle"))
            {
                var pivot = mover.transform;
                Transform bar = pivot.Find("Hazard collision");
                if (bar == null) continue;
                var serialized = new SerializedObject(mover);
                var motion = serialized.FindProperty("travel");
                Vector3 travel = motion.vector3Value;
                float swing = serialized.FindProperty("swingDegrees").floatValue;
                float deckWidth = bar.localScale.x / .56f;
                Vector3 bottom = pivot.position - Vector3.up * .53f;
                if (Physics.Raycast(bottom + Vector3.up * 1.4f, Vector3.down, out RaycastHit floor, 3f,
                    1 << 6, QueryTriggerInteraction.Ignore) && floor.rigidbody == null)
                    bottom.y = floor.point.y;

                bool upperArm = Mathf.Abs(travel.y) > .1f;
                bool slides = !upperArm && travel.sqrMagnitude > .05f;
                if (slides) motion.vector3Value = travel.normalized * (deckWidth * .17f);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                float rest = upperArm ? .58f + Mathf.Abs(travel.y) + Mathf.Abs(Mathf.Sin(swing * Mathf.Deg2Rad)) * .3f : .59f;
                pivot.position = bottom + Vector3.up * rest;
                pivot.position += Vector3.up * RequiredArmLift(mover);
                bar.GetComponent<MeshRenderer>().sharedMaterial = palette[1];
                var casing = new CircuitMesh(pivot.position, palette.Length);
                for (int face = -1; face <= 1; face += 2)
                    casing.Box(4, pivot.position + pivot.forward * (face * .282f),
                        new Vector3(bar.localScale.x * .82f, .13f, .025f), pivot.rotation);
                casing.Save("Moving arm · light strip " + index, pivot, asset, palette);

                var support = new CircuitMesh(bottom, palette.Length);
                float height = upperArm ? rest + Mathf.Abs(travel.y) + .75f : 2.2f;
                if (upperArm || slides)
                {
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Vector3 outer = bottom + pivot.right * (s * (deckWidth * .5f + .25f));
                        support.Beam(1, outer - Vector3.up * 1.25f, outer + Vector3.up * height, .41f, .64f);
                        support.Box(2, outer + Vector3.up * (height - .27f), new Vector3(.72f, .55f, .82f), pivot.rotation);
                    }
                    if (upperArm) support.Box(1, bottom + Vector3.up * height, new Vector3(deckWidth + .7f, .4f, .78f), pivot.rotation);
                }
                else
                {
                    support.Revolve(2, bottom, pivot.rotation, 10, new Vector2(.51f, -.32f), new Vector2(.51f, -.07f));
                }
                support.Save("Barrier support " + index++, route.transform, asset, palette);
            }
        }

        private static float RequiredArmLift(TrackMover mover)
        {
            Transform arm = mover.transform.Find("Hazard collision");
            Vector3 half = Vector3.Scale(arm.GetComponent<BoxCollider>().size, arm.lossyScale) * .5f;
            var settings = new SerializedObject(mover);
            Vector3 travel = settings.FindProperty("travel").vector3Value;
            float period = settings.FindProperty("periodSeconds").floatValue;
            float spin = settings.FindProperty("spinDegreesPerSecond").floatValue;
            float swing = settings.FindProperty("swingDegrees").floatValue;
            float interval = Mathf.Abs(spin) > .01f ? Mathf.Max(period, 360f / Mathf.Abs(spin)) : period;
            float rise = 0;
            for (int step = 0; step < 64; step++)
            {
                float time = interval * step / 63f;
                float wave = Mathf.Sin(time * Mathf.PI * 2 / period);
                var direction = mover.transform.rotation * Quaternion.Euler(swing * wave, spin * time, 0);
                Vector3 at = mover.transform.position + travel * wave;
                for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                for (int y = -1; y <= 1; y += 2)
                {
                    Vector3 tip = at + direction * new Vector3(x * half.x, y * half.y, z * half.z);
                    var hits = Physics.RaycastAll(tip + Vector3.up * .95f, Vector3.down, 2.5f, 1 << 6,
                        QueryTriggerInteraction.Ignore);
                    foreach (var hit in hits)
                        if (hit.rigidbody == null && hit.normal.y > .65f)
                            rise = Mathf.Max(rise, hit.point.y + .065f - tip.y);
                }
            }
            return rise;
        }

        public static void CheckArmClearances() => CheckArmClearances(1);

        public static void CheckRedesignedArmClearances() => CheckArmClearances(2);

        private static void CheckArmClearances(int firstTrack)
        {
            for (int i = firstTrack; i <= 4; i++)
            {
                string track = $"Track{i:00}";
                var scene = EditorSceneManager.OpenScene(Root + "Scenes/Tracks/" + track + ".unity");
                CircuitSetDress.Palette(i - 1);
                var route = Object.FindAnyObjectByType<TrackRoute>();
                Physics.SyncTransforms();
                int changed = 0;
                foreach (var mover in route.GetComponentsInChildren<TrackMover>().Where(m => m.name == "Synchronized obstacle"))
                {
                    float lift = RequiredArmLift(mover);
                    if (lift < .009f) continue;
                    mover.transform.position += Vector3.up * lift;
                    changed++;
                }
                if (changed == 0) continue;
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log($"RACEBALL4 {track}: adjusted the clearance of {changed} moving arms across their motion ranges.");
            }
            EditorSceneManager.OpenScene(Root + "Scenes/Menus/MainMenu.unity");
            AssetDatabase.SaveAssets();
        }

        private static void SetFog(int track)
        {
            if (track is 1 or 2)
            {
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Exponential;
                RenderSettings.fogDensity = track == 1 ? .0042f : .0054f;
                RenderSettings.fogColor = track == 1 ? new Color(.09f, .10f, .24f) : new Color(.23f, .10f, .08f);
            }
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.InSelectionHierarchy)]
        private static void DrawCourse(TrackRoute route, GizmoType selection)
        {
            string mode = RaceEnvironment.Read("RACE_BALL_ENV");
            if (string.IsNullOrEmpty(mode)) mode = EditorPrefs.GetString("RaceBall.Environment", "development");
            if (string.Equals(mode, "production", StringComparison.OrdinalIgnoreCase) || route.waypoints == null) return;
            Gizmos.color = Color.cyan;
            for (int i = 1; i < route.waypoints.Length; i++) Gizmos.DrawLine(route.waypoints[i - 1], route.waypoints[i]);
            foreach (var gate in route.GetComponentsInChildren<TrackGate>())
            {
                if (!gate.TryGetComponent(out BoxCollider collider)) continue;
                Gizmos.color = gate.name.StartsWith("Shortcut checkpoint", StringComparison.Ordinal) ? Color.yellow : Color.cyan;
                Gizmos.matrix = gate.transform.localToWorldMatrix;
                Gizmos.DrawWireCube(collider.center, collider.size);
            }
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
