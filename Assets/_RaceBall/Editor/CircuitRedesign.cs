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
    internal static class CircuitRedesign
    {
        private const string Root = "Assets/_RaceBall/";
        private const string Geometry = Root + "Art/Models/Circuit Redesign";
        private const string Surface = "Refined track surface";
        private const string SurfaceMarker = "Rounded driving deck";
        private const int DeckLayer = 6;

        private struct Span
        {
            public Vector3 from, to;
            public float width;
        }

        private enum Crossing { Traverse, Lift, Diagonal }

        private struct Transfer
        {
            public int section;
            public Vector3 approach, landing;
            public float width;
            public Crossing kind;
        }

        private readonly struct Sample
        {
            public readonly Vector3 position;
            public readonly float width;
            public Sample(Vector3 position, float width) { this.position = position; this.width = width; }
        }

        private sealed class Profile
        {
            private readonly int track;
            private readonly Vector3 origin, axis;
            private readonly float length;
            private readonly float[] lifts;

            public Profile(int track, List<Span> road, List<Transfer> transfers)
            {
                this.track = track;
                origin = road[0].from;
                axis = Flat(road[^1].to - origin);
                length = Mathf.Max(300f, Station(road[^1].to));
                lifts = transfers.Where(item => item.kind == Crossing.Lift).Select(item => Station(item.landing)).ToArray();
            }

            private float Station(Vector3 point) => Vector3.Dot(point - origin, axis);

            public float Height(Vector3 point)
            {
                float station = Station(point);
                float envelope = Mathf.SmoothStep(0f, 1f, station / 42f)
                    * Mathf.SmoothStep(0f, 1f, (length - station) / 45f);
                float profile = track switch
                {
                    2 => (Mathf.Sin(station / 31f) * 8.5f + Mathf.Sin(station / 77f) * 4.5f) * envelope,
                    4 => (Mathf.Sin(station / 40f) * 6.0f + Mathf.Sin(station / 66f) * 3.5f) * envelope,
                    _ => 0
                };
                foreach (float landing in lifts)
                {
                    float offset = station - landing;
                    profile += 3.3f * Mathf.SmoothStep(0, 1, (offset + 8.0f) / 7.5f)
                        * Mathf.SmoothStep(1, 0, (offset - 2f) / 26f);
                }
                return profile;
            }

            public Vector3 Move(Vector3 point) => point + Vector3.up * Height(point);
        }

        public static void Apply()
        {
            if (!AssetDatabase.IsValidFolder(Geometry)) AssetDatabase.CreateFolder(Root + "Art/Models", "Circuit Redesign");
            for (int track = 2; track <= 4; track++) Redesign(track);
            RaceBallEntry.Restore();
            AssetDatabase.SaveAssets();
        }

        private static void Redesign(int track)
        {
            string id = $"Track{track:00}";
            var scene = EditorSceneManager.OpenScene(Root + "Scenes/Tracks/" + id + ".unity");
            var route = Object.FindAnyObjectByType<TrackRoute>();
            Transform parent = route.transform.Find(Surface);
            if (parent.Find(SurfaceMarker) != null) return;

            Transform[] previous = parent.Cast<Transform>().ToArray();
            var main = Read(previous, "Continuous deck");
            var branches = Read(previous, "Maintenance branch");
            if (main.Count < 60 || branches.Count == 0) throw new InvalidOperationException($"Missing road geometry for {id}.");
            string asset = $"{Geometry}/{id} driving surface.asset";
            if (AssetDatabase.LoadMainAssetAtPath(asset) != null)
                throw new InvalidOperationException($"{asset} already exists for an unsaved scene.");

            Vector3 first = main[0].from;
            if (track == 3) AddFoundryTransferGaps(main, branches);
            var transfers = track == 2 ? new List<Transfer>() : SelectTransfers(main, branches, track);
            var profile = new Profile(track, main, transfers);
            MoveRouteObjects(route, parent, profile, first);

            var palette = CircuitSetDress.Palette(track - 1);
            var road = new GameObject(SurfaceMarker).transform;
            road.SetParent(parent, false);
            var support = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>("Assets/ThirdParty/MarbleRacing/Materials/Track.physicMaterial");
            var continuous = BuildRoute(main, profile, road, asset, palette, support, track, false);
            var alternate = BuildRoute(branches, profile, road, asset, palette, support, track, true);
            foreach (Transform item in previous) Object.DestroyImmediate(item.gameObject);

            var machinery = new GameObject("Transfer mechanisms").transform;
            machinery.SetParent(route.transform, false);
            foreach (Transfer item in transfers) BuildTransfer(item, profile, machinery, asset, palette, support);

            var path = continuous.Concat(alternate).ToArray();
            var architecture = route.transform.Find("Circuit architecture and landmarks");
            new CircuitSetDress(track - 1, route, path, palette, asset).ReplaceDistricts(architecture);
            RelocateLegacyScenery(route, path, id, track);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException($"Could not save {id}.");
            Debug.Log($"RACEBALL6 {id}: {continuous.Count} curved road sections, {alternate.Count} alternate sections, {transfers.Count} shuttles.");
        }

        public static void RepairLegacyApproaches()
        {
            foreach (int track in new[] { 2, 4 })
            {
                string id = $"Track{track:00}";
                var scene = EditorSceneManager.OpenScene(Root + "Scenes/Tracks/" + id + ".unity");
                var route = Object.FindAnyObjectByType<TrackRoute>();
                Transform revised = route.transform.Find(Surface).Find(SurfaceMarker);
                if (revised.Find("Legacy approaches") != null) continue;
                Vector3 entry = revised.GetChild(0).position;
                int join = Enumerable.Range(0, route.waypoints.Length)
                    .OrderBy(i => (route.waypoints[i] - entry).sqrMagnitude).First();
                Physics.SyncTransforms();
                var approaches = FindLegacyGaps(route.waypoints.Take(join + 1).ToArray());

                var repairs = new GameObject("Legacy approaches").transform;
                repairs.SetParent(revised, false);
                var materials = CircuitSetDress.Palette(track - 1);
                var support = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>("Assets/ThirdParty/MarbleRacing/Materials/Track.physicMaterial");
                string asset = $"{Geometry}/{id} driving surface.asset";
                for (int i = 0; i < approaches.Count; i++)
                    BuildMeshes(approaches[i], repairs, asset, materials, support, track, false, (i + 1) * 1000);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException($"Could not save approach repairs in {id}.");
                Debug.Log($"RACEBALL6 {id}: {approaches.Count} legacy links with matching collision.");
            }
            RaceBallEntry.Restore();
            AssetDatabase.SaveAssets();
        }

        private static List<List<Sample>> FindLegacyGaps(Vector3[] waypoints)
        {
            var points = new List<Vector3>();
            var surface = new List<float?>();
            for (int i = 0; i < waypoints.Length - 1; i++)
            {
                Vector3 from = waypoints[i], to = waypoints[i + 1];
                int sections = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / 1.0f));
                for (int s = 0; s < sections; s++)
                {
                    Vector3 location = Vector3.Lerp(from, to, (float)s / sections);
                    points.Add(location);
                    bool hasDeck = Physics.Raycast(location + Vector3.up * 1.45f, Vector3.down, out RaycastHit hit,
                        3.35f, 1 << DeckLayer, QueryTriggerInteraction.Ignore);
                    surface.Add(hasDeck ? hit.point.y : null);
                }
            }

            var links = new List<List<Sample>>();
            int first = 1;
            while (first < points.Count - 1)
            {
                if (surface[first].HasValue || !surface[first - 1].HasValue)
                {
                    first++;
                    continue;
                }
                int last = first + 1;
                while (last < points.Count && !surface[last].HasValue) last++;
                if (last < points.Count && last - first >= 5)
                {
                    var lane = new List<Span>();
                    Vector3 previous = points[first - 1];
                    previous.y = surface[first - 1].Value - .028f;
                    float target = surface[last].Value - .028f;
                    Vector3 start = previous;
                    for (int i = first + 1; i <= last; i += 2)
                    {
                        Vector3 current = points[i];
                        current.y = Mathf.Lerp(start.y, target, (float)(i - first + 1) / (last - first + 1));
                        lane.Add(new Span { from = previous, to = current, width = 4.9f });
                        previous = current;
                    }
                    Vector3 destination = points[last];
                    destination.y = target;
                    if ((destination - previous).sqrMagnitude > .05f)
                        lane.Add(new Span { from = previous, to = destination, width = 4.9f });
                    if (lane.Count > 0) links.Add(Smooth(lane, 0, lane.Count));
                }
                first = last;
            }
            return links;
        }

        private static List<Span> Read(IEnumerable<Transform> parts, string name)
        {
            var spans = new List<Span>();
            foreach (Transform part in parts)
            {
                if (!part.name.StartsWith(name, StringComparison.Ordinal) || !part.TryGetComponent(out MeshCollider collider)) continue;
                Mesh mesh = collider.sharedMesh;
                Vector3[] vertices = mesh.vertices;
                int[] top = mesh.GetIndices(0);
                for (int i = 0; i < top.Length; i += 6)
                {
                    Vector3 a = part.TransformPoint(vertices[top[i]]);
                    Vector3 b = part.TransformPoint(vertices[top[i + 1]]);
                    Vector3 c = part.TransformPoint(vertices[top[i + 2]]);
                    Vector3 d = part.TransformPoint(vertices[top[i + 5]]);
                    spans.Add(new Span { from = (a + d) * .5f, to = (b + c) * .5f,
                        width = (Vector3.Distance(a, d) + Vector3.Distance(b, c)) * .5f });
                }
            }
            return spans;
        }

        private static void AddFoundryTransferGaps(List<Span> main, List<Span> branches)
        {
            var obstacles = Object.FindObjectsByType<TrackMover>().Select(mover => mover.transform.position)
                .Concat(Object.FindObjectsByType<TrackGate>().Select(gate => gate.transform.position)).ToArray();
            var created = new List<Vector3>();
            foreach (float portion in new[] { .15f, .55f })
            {
                int target = Mathf.RoundToInt(main.Count * portion);
                foreach (int i in Enumerable.Range(7, main.Count - 16).OrderBy(i => Mathf.Abs(i - target)))
                {
                    Span span = main[i];
                    Vector3 center = (span.from + span.to) * .5f;
                    if ((span.to - span.from).magnitude < 16f || obstacles.Any(point => (point - center).sqrMagnitude < 16f * 16f)
                        || created.Any(point => (point - center).sqrMagnitude < 92f * 92f)
                        || branches.Any(piece => Distance(center, piece.from, piece.to) < 18f)) continue;
                    Vector3 direction = (span.to - span.from).normalized;
                    var continuation = span;
                    span.to = center - direction * 3.2f;
                    continuation.from = center + direction * 3.2f;
                    main[i] = span;
                    main.Insert(i + 1, continuation);
                    created.Add(center);
                    break;
                }
            }
        }

        private static List<Transfer> SelectTransfers(List<Span> main, List<Span> branches, int track)
        {
            var choices = new List<int>();
            for (int i = 0; i < main.Count - 1; i++)
            {
                var a = main[i];
                var b = main[i + 1];
                float gap = Vector3.Distance(a.to, b.from);
                Vector3 heading = Flat(b.from - a.to);
                if (gap < 1.3f || gap > 7.5f || Vector3.Dot(heading, Flat(a.to - a.from)) < .94f
                    || Vector3.Dot(heading, Flat(b.to - b.from)) < .94f) continue;
                if (branches.Any(piece => Distance((a.to + b.from) * .5f, piece.from, piece.to) < 13f)) continue;
                choices.Add(i);
            }
            if (choices.Count < 2) throw new InvalidOperationException($"Insufficient transfer sites on Track{track:00}.");

            int count = track == 3 ? Mathf.Min(4, choices.Count) : Mathf.Min(3, choices.Count);
            var transfers = new List<Transfer>();
            for (int n = 0; n < count; n++)
            {
                int i = choices[Mathf.RoundToInt((float)n / (count - 1) * (choices.Count - 1))];
                Span a = main[i], b = main[i + 1];
                float oldLength = Vector3.Distance(a.to, b.from);
                float trimming = (track == 3 ? 11.7f : 13.0f) - oldLength;
                a.to -= (a.to - a.from).normalized * Mathf.Min(trimming * .5f, Vector3.Distance(a.from, a.to) * .32f);
                b.from += (b.to - b.from).normalized * Mathf.Min(trimming * .5f, Vector3.Distance(b.from, b.to) * .32f);
                main[i] = a;
                main[i + 1] = b;
                Crossing kind = track == 3
                    ? new[] { Crossing.Traverse, Crossing.Lift, Crossing.Diagonal, Crossing.Traverse }[n]
                    : new[] { Crossing.Diagonal, Crossing.Lift, Crossing.Traverse }[n];
                transfers.Add(new Transfer { section = i, kind = kind, approach = a.to, landing = b.from,
                    width = Mathf.Min(a.width, b.width) });
            }
            return transfers;
        }

        private static void MoveRouteObjects(TrackRoute route, Transform surface, Profile profile, Vector3 first)
        {
            int join = Enumerable.Range(0, route.waypoints.Length).OrderBy(i => (route.waypoints[i] - first).sqrMagnitude).First();
            for (int i = join; i < route.waypoints.Length; i++) route.waypoints[i] = profile.Move(route.waypoints[i]);
            var architecture = route.transform.Find("Circuit architecture and landmarks");
            foreach (Transform child in route.transform)
            {
                if (child == surface || child == architecture) continue;
                child.position = profile.Move(child.position);
            }
            architecture.Find("Finish gantry").position = profile.Move(architecture.Find("Finish gantry").position);
            foreach (Transform module in architecture)
                if (module.name == "Recessed service module") module.position = profile.Move(module.position);
            var gates = Object.FindObjectsByType<TrackGate>().Where(gate => !gate.name.StartsWith("Shortcut checkpoint"));
            foreach (TrackGate gate in gates)
                if (gate.CheckpointIndex > 0 && gate.CheckpointIndex < route.checkpoints.Length && gate.transform.IsChildOf(route.transform))
                    route.checkpoints[gate.CheckpointIndex] = gate.transform.position;
            route.checkpoints[^1] = Object.FindObjectsByType<TrackGate>().Single(gate => gate.CheckpointIndex == 0).transform.position;
            EditorUtility.SetDirty(route);

            var race = new SerializedObject(Object.FindAnyObjectByType<TrackRace>());
            var fallHeight = race.FindProperty("fallHeight");
            float lowestWaypoint = route.waypoints.Min(waypoint => waypoint.y);
            fallHeight.floatValue = Mathf.Min(fallHeight.floatValue, Mathf.Floor(lowestWaypoint) - 10f);
            race.ApplyModifiedPropertiesWithoutUndo();
        }

        private static List<(Vector3 A, Vector3 B)> BuildRoute(List<Span> spans, Profile profile, Transform road, string asset,
            Material[] palette, PhysicsMaterial support, int track, bool branch)
        {
            var path = new List<(Vector3 A, Vector3 B)>();
            for (int first = 0; first < spans.Count;)
            {
                int end = first + 1;
                while (end < spans.Count && (spans[end - 1].to - spans[end].from).sqrMagnitude < .06f) end++;
                var smooth = Smooth(spans, first, end);
                for (int i = 0; i < smooth.Count; i++) smooth[i] = new Sample(profile.Move(smooth[i].position), smooth[i].width);
                int offset = path.Count;
                for (int i = 1; i < smooth.Count; i++) path.Add((smooth[i - 1].position, smooth[i].position));
                BuildMeshes(smooth, road, asset, palette, support, track, branch, offset);
                first = end;
            }
            return path;
        }

        private static List<Sample> Smooth(List<Span> road, int first, int end)
        {
            var samples = new List<Sample> { new Sample(road[first].from, road[first].width) };
            void Line(Vector3 target, float width)
            {
                Sample start = samples[^1];
                int cuts = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(start.position, target) / 2.8f));
                for (int i = 1; i <= cuts; i++)
                {
                    float fraction = (float)i / cuts;
                    samples.Add(new Sample(Vector3.Lerp(start.position, target, fraction), Mathf.Lerp(start.width, width, fraction)));
                }
            }

            for (int i = first; i < end - 1; i++)
            {
                Span a = road[i], b = road[i + 1];
                Vector3 node = (a.to + b.from) * .5f;
                Vector3 incoming = (node - a.from).normalized;
                Vector3 outgoing = (b.to - node).normalized;
                float trim = Mathf.Min(7.1f, Mathf.Min((node - a.from).magnitude, (b.to - node).magnitude) * .44f);
                if (trim < .35f || Vector3.Angle(incoming, outgoing) < 3f)
                {
                    Line(node, (a.width + b.width) * .5f);
                    continue;
                }
                Vector3 entry = node - incoming * trim;
                Vector3 exit = node + outgoing * trim;
                Line(entry, a.width);
                const int curveSamples = 9;
                for (int sample = 1; sample <= curveSamples; sample++)
                {
                    float t = (float)sample / curveSamples;
                    Vector3 curve = Vector3.Lerp(Vector3.Lerp(entry, node, t), Vector3.Lerp(node, exit, t), t);
                    samples.Add(new Sample(curve, Mathf.Lerp(a.width, b.width, t)));
                }
            }
            Line(road[end - 1].to, road[end - 1].width);
            return samples;
        }

        private static void BuildMeshes(List<Sample> samples, Transform route, string asset, Material[] palette,
            PhysicsMaterial support, int track, bool branch, int offset)
        {
            Vector3 Right(int i)
            {
                var heading = samples[Mathf.Min(i + 1, samples.Count - 1)].position - samples[Mathf.Max(0, i - 1)].position;
                return Vector3.Cross(Vector3.up, Flat(heading)) * (samples[i].width * .5f);
            }
            int sections = samples.Count - 1;
            for (int first = 0; first < sections; first += 34)
            {
                CircuitMesh solid = new(samples[first].position, palette.Length);
                CircuitMesh paint = new(samples[first].position, palette.Length);
                int last = Mathf.Min(sections, first + 34);
                for (int i = first; i < last; i++)
                {
                    Vector3 left = Right(i), right = Right(i + 1);
                    Vector3 A(float x, float y = 0) => samples[i].position + left * x + Vector3.up * y;
                    Vector3 B(float x, float y = 0) => samples[i + 1].position + right * x + Vector3.up * y;
                    float length = Vector3.Distance(A(0), B(0));
                    int floor = branch ? 5 : (offset + i) / 18 % 4 == 1 ? 8 : 0;
                    solid.Quad(floor, A(-1), B(-1), B(1), A(1), samples[i].width, length);
                    solid.Quad(1, A(-1, -.57f), B(-1, -.57f), B(-1), A(-1));
                    solid.Quad(1, A(1), B(1), B(1, -.57f), A(1, -.57f));
                    solid.Quad(1, A(1, -.57f), B(1, -.57f), B(-1, -.57f), A(-1, -.57f));
                    if (i == 0) solid.Quad(1, A(-1, -.57f), A(-1), A(1), A(1, -.57f));
                    if (i == sections - 1) solid.Quad(1, B(-1), B(-1, -.57f), B(1, -.57f), B(1));

                    float riseA = i == 0 || branch ? 0f : track == 2 ? .43f : .29f;
                    float riseB = i == sections - 1 || branch ? 0f : track == 2 ? .43f : .29f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float low = side < 0 ? -.99f : .91f, high = side < 0 ? -.91f : .99f;
                        if (!branch)
                        {
                            solid.Quad(1, A(low, riseA), B(low, riseB), B(high, riseB), A(high, riseA));
                            solid.Quad(1, A(low), B(low), B(low, riseB), A(low, riseA));
                            solid.Quad(1, A(high, riseA), B(high, riseB), B(high), A(high));
                        }
                        paint.Quad(branch ? 2 : 3, A(low + .012f, riseA + .016f), B(low + .012f, riseB + .016f),
                            B(high - .012f, riseB + .016f), A(high - .012f, riseA + .016f));
                    }

                    if (!branch && i % (track == 2 ? 3 : 4) == 0)
                    {
                        if (track == 2)
                            paint.Quad(4, A(-.028f, .019f), B(-.028f, .019f), B(.028f, .019f), A(.028f, .019f));
                        else
                            foreach (float lane in track == 3 ? new[] { -.69f, .69f } : new[] { -.31f, .31f })
                                paint.Quad(4, A(lane - .027f, .019f), B(lane - .027f, .019f), B(lane + .027f, .019f), A(lane + .027f, .019f));
                    }
                }

                string name = branch ? $"Rounded service deck {offset + first}" : $"Curved track deck {offset + first}";
                GameObject deck = solid.Save(name, route, asset, palette);
                deck.layer = DeckLayer;
                var collider = deck.AddComponent<MeshCollider>();
                collider.sharedMaterial = support;
                collider.sharedMesh = deck.GetComponent<MeshFilter>().sharedMesh;
                paint.Save(name + " · deck markings", route, asset, palette).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private static void BuildTransfer(Transfer transfer, Profile profile, Transform parent, string asset, Material[] palette, PhysicsMaterial surface)
        {
            Vector3 approach = profile.Move(transfer.approach);
            Vector3 landing = profile.Move(transfer.landing);
            Vector3 heading = Flat(landing - approach);
            Vector3 side = Vector3.Cross(Vector3.up, heading);
            Quaternion direction = Quaternion.LookRotation(heading);
            float halfLength = 2.7f;
            float halfWidth = Mathf.Min(2.45f, transfer.width * .4f);
            float offset = transfer.kind == Crossing.Diagonal ? 1.1f : transfer.kind == Crossing.Traverse ? .55f : 0;
            Vector3 board = approach + heading * (halfLength - .045f) - side * offset - Vector3.up * .30f;
            Vector3 leave = landing - heading * (halfLength - .045f) + side * offset - Vector3.up * .30f;
            var deck = new GameObject(transfer.kind + " transfer");
            deck.layer = DeckLayer;
            deck.transform.SetParent(parent, false);
            deck.transform.SetPositionAndRotation(board, direction);
            var body = deck.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var collider = deck.AddComponent<BoxCollider>();
            collider.size = new Vector3(halfWidth * 2, .6f, halfLength * 2);
            collider.sharedMaterial = surface;
            var mover = deck.AddComponent<TrackMover>();
            mover.ConfigureShuttle(leave, transfer.kind == Crossing.Lift ? 2.9f : 2.45f, transfer.kind == Crossing.Lift ? 2.85f : 2.5f);

            var steel = new CircuitMesh(board, palette.Length);
            steel.Box(8, board, collider.size, direction);
            for (int i = -1; i <= 1; i += 2)
            {
                steel.Box(4, board + side * (halfWidth - .26f) * i + Vector3.up * .304f,
                    new Vector3(.15f, .009f, halfLength * 1.75f), direction);
                steel.Box(1, board + side * halfWidth * i - Vector3.up * .41f,
                    new Vector3(.29f, .22f, halfLength * 1.34f), direction);
            }
            steel.Save("Moving deck and lamps", deck.transform, asset, palette);

            var rails = new CircuitMesh(approach, palette.Length);
            for (int i = -1; i <= 1; i += 2)
            {
                Vector3 near = board + side * i * (halfWidth + 1.8f);
                Vector3 far = leave + side * i * (halfWidth + 1.8f);
                rails.Beam(1, near - Vector3.up * .8f, far - Vector3.up * .8f, .64f, .52f);
                rails.Beam(3, near - Vector3.up * .51f, far - Vector3.up * .51f, .12f, .05f);
                rails.Box(2, near - Vector3.up * 2.2f, new Vector3(.76f, 3.2f, .88f), direction);
                rails.Box(2, far - Vector3.up * 2.2f, new Vector3(.76f, 3.2f, .88f), direction);
            }
            rails.Save("Transfer supports and travel guide", parent, asset, palette);
        }

        private static void RelocateLegacyScenery(TrackRoute route, (Vector3 A, Vector3 B)[] road, string scene, int track)
        {
            var full = road.Concat(route.waypoints.Zip(route.waypoints.Skip(1),
                (a, b) => (A: a, B: b))).ToArray();
            foreach (Renderer renderer in Object.FindObjectsByType<Renderer>())
            {
                Transform item = renderer.transform;
                if (item.IsChildOf(route.transform) || item.name is not ("Technology Tower" or "Amethyst Planet" or "Ice Moon" or "Orbital Station Core")) continue;
                if (item.GetComponentInParent<Collider>() != null || item.GetComponentsInChildren<Collider>().Any(collider => collider.enabled)) continue;
                Bounds box = renderer.bounds;
                float radius = new Vector2(box.extents.x, box.extents.z).magnitude;
                float clearance = radius + (track == 4 ? 24f : 13f);
                var nearest = full.OrderBy(span => Distance(box.center, span.A, span.B)).First();
                if (Distance(box.center, nearest.A, nearest.B) >= clearance) continue;
                Vector3 side = Vector3.Cross(Vector3.up, Flat(nearest.B - nearest.A));
                if (side.sqrMagnitude < .5f) side = Vector3.right;
                if (Vector3.Dot(box.center - nearest.A, side) < 0) side = -side;
                Vector3 candidate = box.center;
                int step = 0;
                while (step++ < 85 && full.Any(section => Distance(candidate, section.A, section.B) < clearance))
                    candidate += side * 5f;
                if (full.Any(section => Distance(candidate, section.A, section.B) < clearance))
                    candidate.x = full.Max(section => Mathf.Max(section.A.x, section.B.x)) + clearance + 14f;
                item.position += candidate - box.center;
                Debug.Log($"RACEBALL6 {scene}: cleared {item.name} from the driving corridor.");
            }
        }

        private static float Distance(Vector3 point, Vector3 a, Vector3 b)
        {
            Vector3 delta = b - a;
            Vector3 offset = point - a;
            delta.y = offset.y = 0;
            return (offset - delta * Mathf.Clamp01(Vector3.Dot(offset, delta) / Mathf.Max(delta.sqrMagnitude, .01f))).magnitude;
        }

        private static Vector3 Flat(Vector3 delta) => new Vector3(delta.x, 0, delta.z).normalized;
    }
}
