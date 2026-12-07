using System;
using System.IO;
using System.Linq;
using RaceBall.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RaceBall.StageThree.Editor
{
    internal sealed class CircuitSetDress
    {
        private readonly int track;
        private readonly TrackRoute route;
        private readonly (Vector3 A, Vector3 B)[] road;
        private readonly Material[] palette;
        private readonly string asset;
        private readonly Vector3[] samples;
        private readonly float[] run;
        private Transform root;

        public int Sectors { get; private set; }

        public CircuitSetDress(int track, TrackRoute route, (Vector3 A, Vector3 B)[] road, Material[] palette, string asset)
        {
            this.track = track;
            this.route = route;
            this.road = road;
            this.palette = palette;
            this.asset = asset;
            samples = route.waypoints;
            run = new float[samples.Length];
            for (int i = 1; i < samples.Length; i++) run[i] = run[i - 1] + Vector3.Distance(samples[i - 1], samples[i]);
        }

        public void Build(Vector3 start, TrackGate finish)
        {
            root = new GameObject("Circuit architecture and landmarks").transform;
            root.SetParent(route.transform, false);
            StartGrid(start);
            Portal("Finish gantry", finish.transform.position, finish.transform.forward, 12.5f, "FINISH");
            if (track == 2) MagmaBasin();
            foreach (TrackGate gate in route.GetComponentsInChildren<TrackGate>().Where(g => g.name.StartsWith("Shortcut checkpoint")))
                MaintenanceBay(gate);

            BuildDistricts();
        }

        internal void ReplaceDistricts(Transform architecture)
        {
            root = architecture;
            foreach (Transform sector in root.Cast<Transform>().Where(child => child.name.StartsWith("Sector ", StringComparison.Ordinal)).ToArray())
                UnityEngine.Object.DestroyImmediate(sector.gameObject);
            BuildDistricts();
        }

        private void BuildDistricts()
        {
            float spacing = track == 3 ? 59 : 45;
            for (float distance = 25; distance < run[^1] - 20; distance += spacing)
            {
                Vector3 center = Along(distance, out Vector3 forward) - Vector3.up * .52f;
                Vector3 lateral = Vector3.Cross(Vector3.up, forward);
                Quaternion frame = Quaternion.LookRotation(forward);
                int district = Mathf.Min(3, (int)(distance / run[^1] * 4));
                int variant = Sectors % 4;
                float side = ((Sectors + district) % 2 == 0 ? 1f : -1f);
                int foregroundClearance = track == 3 ? 25 : track == 1 ? 19 : 17;
                float foregroundDistance = (track == 3 ? 30 : 22) + variant * 2;
                Vector3 site = ClearSite(center, lateral * side, foregroundClearance, foregroundDistance);
                Vector3 backdrop = ClearSite(center + forward * (22 + variant * 3), -lateral * side, 23, 49 + district * 8);
                var sector = new CircuitMesh(center, palette.Length);
                TrackUnderpinning(sector, center, frame, variant);
                if (variant == 1 && track != 3) OverheadFrame(sector, center, frame, district);
                switch (track)
                {
                    case 0: SkyDistrict(sector, site, backdrop, frame, district, variant); break;
                    case 1: CityDistrict(sector, center, site, backdrop, frame, district, variant); break;
                    case 2: FoundryDistrict(sector, site, backdrop, frame, district, variant); break;
                    case 3: OrbitDistrict(sector, center, site, backdrop, frame, district, variant); break;
                }
                var landmark = sector.Save($"Sector {district + 1:00} · {Sectors + 1:00}", root, asset, palette);
                // Geometry is already combined by sightline sector. Keep large backdrop clusters out of shadow maps.
                landmark.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                Sectors++;
            }
        }

        private Vector3 Along(float distance, out Vector3 heading)
        {
            int index = Array.BinarySearch(run, distance);
            if (index < 0) index = ~index;
            index = Mathf.Clamp(index, 1, samples.Length - 1);
            heading = Flat(samples[index] - samples[index - 1]);
            return Vector3.Lerp(samples[index - 1], samples[index], Mathf.InverseLerp(run[index - 1], run[index], distance));
        }

        private static Vector3 Flat(Vector3 vector) => Vector3.ProjectOnPlane(vector, Vector3.up).normalized;

        private Vector3 ClearSite(Vector3 origin, Vector3 side, float footprint, float preferred)
        {
            side = Flat(side);
            if (side.sqrMagnitude < .1f) side = Vector3.right;
            Vector3 place = origin + side * preferred;
            for (int attempt = 0; attempt < 80; attempt++)
            {
                bool clear = true;
                for (int i = 1; i < samples.Length; i++)
                {
                    if (DistanceToLane(place, samples[i - 1], samples[i]) < footprint * footprint) { clear = false; break; }
                }
                clear &= !road.Any(span => DistanceToLane(place, span.A, span.B) < footprint * footprint);
                if (clear) return place;
                place += side * 4.5f;
            }
            var envelope = new Bounds(samples[0], Vector3.zero);
            foreach (Vector3 point in samples) envelope.Encapsulate(point);
            return new Vector3(envelope.max.x + footprint + 12f, origin.y,
                Mathf.Clamp(origin.z, envelope.min.z, envelope.max.z));
        }

        private static float DistanceToLane(Vector3 place, Vector3 start, Vector3 end)
        {
            Vector3 delta = end - start, offset = place - start;
            delta.y = offset.y = 0;
            float along = Mathf.Clamp01(Vector3.Dot(offset, delta) / Mathf.Max(delta.sqrMagnitude, .01f));
            return (offset - delta * along).sqrMagnitude;
        }

        private void StartGrid(Vector3 start)
        {
            Vector3 direction = route.startForward;
            Vector3 ground = start;
            if (Physics.Raycast(start + Vector3.up * .5f, Vector3.down, out var hit, 5, 1 << 6,
                QueryTriggerInteraction.Ignore))
                ground.y = hit.point.y;
            else ground.y -= .61f;

            CreateStartingPlatform(ground, direction);
            Portal("Start gantry", ground + direction * 6.1f, direction, 12.4f, "START");
        }

        internal void BuildMeasuredStart(Transform architecture, Vector3 ground, Vector3 direction,
            Vector3 portal, Vector3 portalDirection, float opening)
        {
            root = architecture;
            CreateStartingPlatform(ground, direction);
            Portal("Start gantry", portal, portalDirection, opening, "START");
        }

        private void CreateStartingPlatform(Vector3 ground, Vector3 direction)
        {
            Quaternion heading = Quaternion.LookRotation(direction);
            var platform = new CircuitMesh(ground, palette.Length);
            platform.Box(0, ground - Vector3.up * .17f, new Vector3(6.35f, .46f, 6.5f), Quaternion.identity);
            GameObject deck = platform.Save("Starting platform", root, asset, palette);
            deck.layer = 6;
            var body = deck.AddComponent<BoxCollider>();
            body.center = -Vector3.up * .17f;
            body.size = new Vector3(6.35f, .46f, 6.5f);
            // The markers and shoulders live on the same transform as the physical start platform.
            var detail = new CircuitMesh(ground, palette.Length);
            Vector3 side = Vector3.right;
            for (int k = -1; k <= 1; k++)
            {
                Vector3 lane = ground + side * (k * 1.65f) + Vector3.up * .067f;
                detail.Box(2, lane - Vector3.forward * 1.2f, new Vector3(1.16f, .018f, .12f), Quaternion.identity);
                for (int s = -1; s <= 1; s += 2)
                    detail.Box(3, lane + side * (s * .58f), new Vector3(.042f, .016f, 2.4f), Quaternion.identity);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                detail.Box(1, ground + side * (s * 3.1f) - Vector3.up * .22f, new Vector3(.16f, .54f, 6.45f), Quaternion.identity);
                detail.Box(3, ground + side * (s * 3.09f) + Vector3.up * .055f, new Vector3(.09f, .017f, 6.15f), Quaternion.identity);
            }
            detail.Save("Staging lane lines", deck.transform, asset, palette).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            deck.transform.rotation = heading;

            var serialized = new SerializedObject(route);
            serialized.FindProperty("startGrid").objectReferenceValue = deck.transform;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private void Portal(string name, Vector3 position, Vector3 tangent, float opening, string label)
        {
            Quaternion face = Quaternion.LookRotation(Flat(tangent));
            var architecture = new CircuitMesh(position, palette.Length);
            Vector3 right = face * Vector3.right;
            const float clearance = 7.5f;
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 foot = position + right * s * (opening * .5f + .36f);
                architecture.Box(1, foot + Vector3.up * 1.7f, new Vector3(1.4f, 6.7f, 2.1f), face);
                Vector3 top = foot + Vector3.up * clearance - right * s * .8f;
                architecture.Beam(1, foot + Vector3.up * 4.3f, top, 1.1f, 1.6f);
                architecture.Beam(2, foot + Vector3.up * 1.1f - face * Vector3.forward,
                    foot + Vector3.up * 4.9f - face * Vector3.forward, .39f, .12f);
                architecture.Beam(3, foot + Vector3.up * .68f - face * Vector3.forward * 1.06f,
                    foot + Vector3.up * 4.4f - face * Vector3.forward * 1.06f, .16f, .085f);
            }
            architecture.Box(1, position + Vector3.up * clearance, new Vector3(opening - .4f, 1.1f, 1.6f), face);
            architecture.Box(2, position + Vector3.up * clearance - face * Vector3.forward * .86f,
                new Vector3(5.3f, 1.05f, .14f), face);
            architecture.Box(4, position + Vector3.up * (clearance + .65f),
                new Vector3(opening - 1.2f, .15f, 1.5f), face);

            var gantry = architecture.Save(name, root, asset, palette);

            var sign = new GameObject(label, typeof(TextMesh)).GetComponent<TextMesh>();
            sign.transform.SetParent(gantry.transform);
            sign.transform.SetPositionAndRotation(position + Vector3.up * clearance - face * Vector3.forward, face);
            sign.text = label;
            sign.anchor = TextAnchor.MiddleCenter;
            sign.alignment = TextAlignment.Center;
            sign.fontSize = 80;
            sign.characterSize = .12f;
            sign.color = new Color(.83f, .95f, 1f);
            sign.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private void MaintenanceBay(TrackGate gate)
        {
            var forward = gate.transform.forward;
            var side = gate.transform.right;
            var candidate = gate.transform.position - forward * 16;
            Vector3 anchor = ClearSite(candidate, side, 4.65f, 5.6f);
            if ((anchor - candidate).sqrMagnitude > 11 * 11)
                anchor = ClearSite(candidate, -side, 4.65f, 5.6f);
            var bay = new CircuitMesh(anchor, palette.Length);
            bay.Box(1, anchor - Vector3.up * 1.65f, new Vector3(5f, 3.1f, 11f), gate.transform.rotation);
            bay.Box(2, anchor - Vector3.up * .35f, new Vector3(5.2f, .32f, 11.2f), gate.transform.rotation);
            bay.Box(2, anchor + Vector3.up * 1.4f, new Vector3(1.42f, 2.8f, 8f), gate.transform.rotation);
            bay.Box(1, anchor + Vector3.up * 2.8f - side * .52f, new Vector3(2.05f, .23f, 8.42f), gate.transform.rotation);
            bay.Box(2, anchor - forward * 2.5f + Vector3.up * .38f, new Vector3(1.45f, .78f, .14f), gate.transform.rotation);
            bay.Save("Recessed service module", root, asset, palette);
        }

        private void TrackUnderpinning(CircuitMesh mesh, Vector3 at, Quaternion rotation, int variant)
        {
            Vector3 right = rotation * Vector3.right;
            Vector3 fore = rotation * Vector3.forward;
            float depth = track == 3 ? 3.8f : 8 + variant * 1.7f;
            if (track == 0)
            {
                mesh.Box(1, at - Vector3.up * 1.35f, new Vector3(7.8f, 1.36f, 5.25f), rotation);
                mesh.Box(2, at - Vector3.up * 1.55f, new Vector3(8f, .31f, 5.56f), rotation);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 top = at + right * (s * 2.8f) - Vector3.up * (track == 0 ? 1.2f : 2.4f);
                Vector3 foot = at + fore * (variant == 2 ? 2.8f : 0) - Vector3.up * depth + right * s * 1.26f;
                mesh.Beam(1, top, foot, 1.15f, 1.2f);
                mesh.Beam(3, top + right * s * .47f, Vector3.Lerp(top, foot, .71f) + right * s * .47f, .19f, .14f);
            }
            if (track == 3) mesh.Box(2, at - Vector3.up * (depth + 1.25f), new Vector3(3.1f, 1.4f, 2.2f), rotation);
        }

        private void OverheadFrame(CircuitMesh mesh, Vector3 at, Quaternion frame, int district)
        {
            if (track is 0 or 3)
            {
                Vector3 center = at + Vector3.up * 2.1f;
                float radius = 7.6f + district * .23f;
                mesh.Arc(1, center, frame, radius, .9f, 1.65f, 14, 5, 175);
                mesh.Arc(3, center - frame * Vector3.forward * .86f, frame, radius, .16f, .035f, 14, 12, 168);
                return;
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 foot = at + frame * Vector3.right * (s * (track == 1 ? 6.6f : 5.8f));
                mesh.Beam(1, foot - Vector3.up * 2.4f, foot + Vector3.up * 8.2f, .73f, .8f);
                mesh.Beam(3, foot + Vector3.up * 2.5f - frame * Vector3.forward * .41f,
                    foot + Vector3.up * 7.9f - frame * Vector3.forward * .41f, .14f, .08f);
            }
            mesh.Box(1, at + Vector3.up * 8.35f, new Vector3(13.7f, .86f, 2.6f), frame);
            mesh.Box(4, at + Vector3.up * 8.38f - frame * Vector3.forward * 1.32f,
                new Vector3(7.7f - district, .19f, .05f), frame);
        }

        private void SkyDistrict(CircuitMesh mesh, Vector3 site, Vector3 backdrop, Quaternion rotation, int quarter, int variant)
        {
            site -= Vector3.up * (variant == 1 ? 4 : 8);
            float island = 7.5f + variant * 1.15f;
            mesh.Revolve(7, site, rotation, 9, new Vector2(0, -19), new Vector2(island * .44f, -16),
                new Vector2(island * .82f, -8), new Vector2(island, -.72f));
            mesh.Revolve(2, site, rotation, 12, new Vector2(island, -.82f), new Vector2(island * .96f, 0),
                new Vector2(island * .71f, .42f), new Vector2(0, .42f));
            float height = 10 + quarter * 2.8f + variant * 2.7f;
            mesh.Revolve(1, site, rotation, 8, new Vector2(2.8f, 0), new Vector2(2.1f, height * .42f),
                new Vector2(1.4f, height), new Vector2(0, height + 2.1f));
            mesh.Revolve(3, site + Vector3.up * (height * .67f), rotation, 14,
                new Vector2(3.85f, -.18f), new Vector2(3.85f, .11f), new Vector2(3.31f, .26f));
            for (int k = -1; k <= 1; k += 2)
            {
                Vector3 station = site + rotation * new Vector3(k * (island * .62f), .15f, k * 2.3f);
                mesh.Box(1, station + Vector3.up * 2.35f, new Vector3(2.6f, 4.5f, 3.5f), rotation);
                mesh.Box(4, station + Vector3.up * 3.1f - rotation * Vector3.forward * 1.76f, new Vector3(1.9f, .31f, .07f), rotation);
            }
            if (variant is 1 or 3)
                mesh.Arc(2, site + Vector3.up * (height + 2.5f), rotation, 5.7f, .8f, 1.2f, 16);
            Cloud(mesh, backdrop - Vector3.up * (17 + quarter * 2), island * 1.4f, rotation, 6);
            Cloud(mesh, site + rotation * new Vector3(2.8f, -18, -8), island, rotation, 6);
        }

        private void CityDistrict(CircuitMesh mesh, Vector3 center, Vector3 site, Vector3 backdrop, Quaternion rotation, int quarter, int variant)
        {
            float floor = -(19 + variant * 2);
            float height = 33 + 5 * variant + 2 * quarter;
            Tower(mesh, site + Vector3.up * floor, rotation, 7 + variant, height, variant + quarter);
            Vector3 outwards = Flat(site - center);
            Vector3 wing = ClearSite(site + rotation * Vector3.forward * 11, outwards, 17f, 16f) + Vector3.up * floor;
            Tower(mesh, wing, rotation, 5.3f, height * .7f, variant + 1);
            float bridge = BridgeElevation(site, wing, site.y + floor + height * .58f);
            if (bridge < Mathf.Min(site.y + floor + height * .9f, wing.y + height * .62f))
            {
                Vector3 left = new Vector3(site.x, bridge, site.z);
                Vector3 right = new Vector3(wing.x, bridge, wing.z);
                mesh.Beam(1, left, right, 2.8f, 1.45f);
                mesh.Beam(3, left + Vector3.up * .64f, right + Vector3.up * .64f, 1.98f, .11f);
            }
            Tower(mesh, backdrop - Vector3.up * 26, rotation, 12, 59 + quarter * 5, variant + 2);
            Vector3 farWing = ClearSite(backdrop + rotation * Vector3.forward * 17, Flat(backdrop - center), 20f, 18f);
            Tower(mesh, farWing - Vector3.up * 31, rotation, 10, 43 + variant * 4, quarter + 4);
        }

        private float BridgeElevation(Vector3 site, Vector3 wing, float height)
        {
            const float shoulder = 6.5f * 6.5f;
            for (int i = 0; i <= 12; i++)
            {
                Vector3 point = Vector3.Lerp(site, wing, i / 12f);
                foreach (var span in road)
                    if (DistanceToLane(point, span.A, span.B) < shoulder)
                        height = Mathf.Max(height, Mathf.Max(span.A.y, span.B.y) + 8.5f);
                for (int p = 1; p < samples.Length; p++)
                    if (DistanceToLane(point, samples[p - 1], samples[p]) < shoulder)
                        height = Mathf.Max(height, Mathf.Max(samples[p - 1].y, samples[p].y) + 8.5f);
            }
            return height;
        }

        private static void Tower(CircuitMesh mesh, Vector3 foot, Quaternion rotation, float width, float height, int style)
        {
            mesh.Box(1, foot + Vector3.up * (height * .45f), new Vector3(width, height * .90f, width * .83f), rotation);
            mesh.Box(2, foot + Vector3.up * (height * .91f), new Vector3(width * .72f, height * .14f, width * .61f), rotation);
            mesh.Beam(2, foot + Vector3.up * (height * .95f), foot + Vector3.up * (height + 4), .33f, .33f);
            for (int face = 0; face < 4; face++)
            {
                Quaternion oriented = rotation * Quaternion.Euler(0, face * 90, 0);
                float depth = width * (face % 2 == 0 ? .417f : .502f);
                for (int floor = 1; floor < 8; floor++)
                {
                    float y = height * floor / 9f;
                    for (int column = -1; column <= 1; column++)
                    {
                        if ((floor * 3 + column + style) % 5 == 0) continue;
                        mesh.Box((floor + column + style) % 5 == 1 ? 4 : 3,
                            foot + oriented * new Vector3(column * width * .225f, y, depth),
                            new Vector3(width * .14f, .28f, .048f), oriented);
                    }
                }
                mesh.Box(2, foot + oriented * new Vector3(-width * .38f, height * .43f, depth + .035f),
                    new Vector3(width * .087f, height * .85f, .16f), oriented);
            }
        }

        private void FoundryDistrict(CircuitMesh mesh, Vector3 site, Vector3 backdrop, Quaternion rotation, int quarter, int variant)
        {
            site -= Vector3.up * (7 + variant * .9f);
            Vector3 pipe = site + rotation * new Vector3(0, 4.4f, 7.5f);
            float height = 9 + quarter * 1.8f + variant * 2;
            mesh.Box(1, site, new Vector3(10.5f, 2.5f, 14.5f), rotation);
            mesh.Box(2, site + Vector3.up * 1.25f, new Vector3(10.95f, .45f, 15.05f), rotation);
            mesh.Revolve(1, pipe, rotation, 12, new Vector2(3.15f, -4), new Vector2(3.15f, 1),
                new Vector2(2.1f, 3.6f), new Vector2(1.55f, height - 3),
                new Vector2(1.95f, height - 2.65f), new Vector2(1.95f, height - 1.3f), new Vector2(.65f, height - 1.15f));
            mesh.Revolve(4, pipe, rotation, 12, new Vector2(2.17f, 3.4f), new Vector2(2.17f, 3.78f));
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 tank = site + rotation * new Vector3(s * 3.35f, 1.55f, -3.1f + s * 1.8f);
                mesh.Revolve(2, tank, rotation, 10, new Vector2(1.4f, 0), new Vector2(1.7f, .56f),
                    new Vector2(1.7f, 4.9f), new Vector2(.8f, 5.7f));
                mesh.Beam(4, tank + Vector3.up * 3.6f, pipe + rotation * new Vector3(s * 2, -.55f, -1.5f), .67f, .67f);
            }
            Vector3 basalt = backdrop - Vector3.up * 19;
            float mesa = 13 + 2 * quarter;
            RockSpurs(mesh, basalt, rotation, mesa, variant);
            if (variant == 2) Cloud(mesh, pipe + Vector3.up * (height + 1.4f), 2.7f, rotation, 6);
        }

        private static void RockSpurs(CircuitMesh mesh, Vector3 basePoint, Quaternion frame, float height, int variant)
        {
            Vector3 Point(int i, float scale, float elevation)
            {
                float angle = Mathf.PI * i / 4;
                float radius = scale * (1 + Mathf.Sin(i * 1.77f + variant) * .17f);
                return basePoint + frame * new Vector3(Mathf.Cos(angle) * radius,
                    elevation + Mathf.Cos(i * 2.03f) * elevation * .13f, Mathf.Sin(angle) * radius);
            }
            for (int i = 0; i < 8; i++)
            {
                var a = Point(i, 14, -4); var b = Point(i + 1, 14, -4);
                var c = Point(i, 8 + variant, height * .56f); var d = Point(i + 1, 8 + variant, height * .56f);
                var e = Point(i, 5.4f, height); var f = Point(i + 1, 5.4f, height);
                mesh.Quad(7, a, c, d, b);
                mesh.Quad(7, c, e, f, d);
                var summit = basePoint + Vector3.up * (height * .99f);
                mesh.Quad(7, e, summit, summit + frame * Vector3.right * .025f, f);
            }
        }

        private void MagmaBasin()
        {
            Vector3 entrance = road[0].A;
            var bounds = new Bounds(entrance, Vector3.zero);
            foreach (var span in road) { bounds.Encapsulate(span.A); bounds.Encapsulate(span.B); }
            Vector3 center = bounds.center;
            center.y = bounds.min.y - 16.5f;
            float x = bounds.extents.x + 150, z = bounds.extents.z + 32;
            var surface = new CircuitMesh(center, palette.Length);
            surface.Quad(8, center + new Vector3(-x, 0, -z), center + new Vector3(-x, 0, z),
                center + new Vector3(x, 0, z), center + new Vector3(x, 0, -z), x * 2 / 58, z * 2 / 58);
            surface.Save("Continuous volcanic basin", root, asset, palette).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private void OrbitDistrict(CircuitMesh mesh, Vector3 trackCenter, Vector3 site, Vector3 backdrop, Quaternion rotation, int quarter, int variant)
        {
            site -= Vector3.up * (4.2f + variant);
            Vector3 axis = rotation * Vector3.right;
            Quaternion station = rotation * Quaternion.Euler(0, variant * 21 + 15, variant * 9 - 16);
            float radius = 6.2f + quarter * 1.45f + variant * .8f;
            mesh.Arc(1, site, station, radius, 1.9f, 3.35f, 24);
            mesh.Arc(4, site - station * Vector3.forward * 1.72f, station, radius, .25f, .085f, 24);
            mesh.Arc(3, site - station * Vector3.forward * 1.77f, station, radius - .57f, .11f, .08f, 24);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 pod = site - Vector3.up * 2 + axis * (s * radius * .68f);
                mesh.Beam(2, pod - axis * 2.2f, site, 1.2f, 1.1f);
                mesh.Revolve(2, pod, rotation, 10, new Vector2(1.5f, -3), new Vector2(2.6f, -2),
                    new Vector2(2.6f, 2.7f), new Vector2(1.1f, 3.4f));
                mesh.Box(3, pod - rotation * Vector3.forward * 2.42f + Vector3.up * 2.2f,
                    new Vector3(2.44f, .33f, .08f), rotation);
            }
            Vector3 outward = Flat(backdrop - trackCenter);
            bool hasRings = variant != 0;
            float planetRadius = radius * (variant % 2 == 0 ? 1.28f : 1.53f);
            if (Sectors % 13 == 3)
            {
                Vector3 distant = backdrop + outward * 125f - Vector3.up * (45 + quarter * 12);
                Vector3 planetSite = ClearSite(distant, outward, planetRadius * 1.7f + 19f, 0);
                Planet(mesh, planetSite, planetRadius * 1.7f, station, hasRings);
            }

            float scale = variant % 2 == 0 ? 1.25f + quarter * .19f : .9f;
            Vector3 satelliteSite = backdrop + Vector3.up * 7;
            if (variant % 2 != 0) satelliteSite += rotation * new Vector3(0, 7, -18);
            satelliteSite = ClearSite(satelliteSite, outward, 10f * scale + 15f, 6f);
            Satellite(mesh, satelliteSite, station, scale);
        }

        private static void Planet(CircuitMesh mesh, Vector3 at, float radius, Quaternion frame, bool rings)
        {
            mesh.Revolve(7, at, frame, 18, new Vector2(0, -radius), new Vector2(radius * .71f, -.71f * radius),
                new Vector2(radius, 0), new Vector2(radius * .71f, .71f * radius), new Vector2(0, radius));
            if (rings)
                mesh.Arc(2, at, frame * Quaternion.Euler(64, 0, 12), radius * 1.36f, .75f, .09f, 24);
        }

        private static void Satellite(CircuitMesh mesh, Vector3 at, Quaternion frame, float scale)
        {
            mesh.Box(1, at, new Vector3(3.8f, 3.4f, 4.7f) * scale, frame);
            mesh.Box(4, at + frame * new Vector3(0, 0, 2.39f) * scale, new Vector3(3.32f, 2.92f, .1f) * scale, frame);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 truss = at + frame * (Vector3.right * s * 4.7f * scale);
                mesh.Beam(2, at, truss, .66f, .72f);
                mesh.Box(2, truss + frame * (Vector3.right * s * 2.35f * scale), new Vector3(6.3f, .25f, 4.42f) * scale, frame);
                for (int cell = 0; cell < 5; cell++)
                    mesh.Box(3, truss + frame * new Vector3(s * cell * 1.06f, .132f, 0) * scale,
                        new Vector3(.82f, .04f, 3.9f) * scale, frame);
            }
        }

        private static void Cloud(CircuitMesh mesh, Vector3 center, float radius, Quaternion rotation, int layer)
        {
            for (int i = -2; i <= 2; i++)
            {
                float peak = 1 - Mathf.Abs(i) * .17f;
                Vector3 at = center + rotation * new Vector3(i * radius * .66f, i % 2 * radius * .14f, i % 2 * radius * .41f);
                mesh.Revolve(layer, at, Quaternion.identity, 10, new Vector2(0, -radius * .27f),
                    new Vector2(radius * peak * .78f, -radius * .15f), new Vector2(radius * peak, 0),
                    new Vector2(radius * peak * .72f, radius * .32f), new Vector2(0, radius * .44f));
            }
        }

        public static Material[] Palette(int track)
        {
            const string path = CircuitRefinement.Root + "Art/Materials/Tracks/";
            string name = $"Track{track + 1:00} Refined ";
            Color deck = new[] { new Color(.27f,.38f,.53f), new Color(.205f,.27f,.39f),
                new Color(.215f,.184f,.181f), new Color(.20f,.24f,.39f) }[track];
            Color shell = new[] { new Color(.36f,.44f,.53f), new Color(.16f,.21f,.33f),
                new Color(.205f,.19f,.20f), new Color(.24f,.27f,.38f) }[track];
            Color trim = new[] { new Color(.60f,.70f,.76f), new Color(.28f,.31f,.51f),
                new Color(.35f,.29f,.25f), new Color(.41f,.38f,.27f) }[track];
            Color primary = ColorFor(track, false), accent = ColorFor(track, true);
            Material Make(string role, Color color, float metal, float smooth, float emit = 0)
            {
                string file = path + name + role + ".mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(file);
                bool create = material == null;
                if (create) material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name + role };
                material.color = color;
                material.SetFloat("_Metallic", metal);
                material.SetFloat("_Smoothness", smooth);
                if (emit > 0)
                {
                    material.EnableKeyword("_EMISSION");
                    material.SetColor("_EmissionColor", color * emit);
                }
                material.enableInstancing = true;
                if (create) AssetDatabase.CreateAsset(material, file);
                else EditorUtility.SetDirty(material);
                return material;
            }

            Material Existing(string name) => AssetDatabase.LoadAssetAtPath<Material>(CircuitRefinement.Root +
                "Art/Materials/Environment/" + name + ".mat");
            string land = new[] { "Skyway Rock", "City Dark Alloy", "Volcanic Basalt", "Amethyst Planet" }[track];
            var drive = Make("Drive surface", deck, .23f, .35f);
            ApplyDeckPanels(drive);
            return new[] {
                drive, Make("Structural alloy", shell, .4f, .31f),
                Make("Service trim", trim, .43f, .30f), Make("Circuit light", primary, .13f, .29f, 1.35f),
                Make("Sector accent", accent, .12f, .31f, .85f), Make("Inset", deck * .68f, .19f, .26f),
                track == 2 ? Make("Vapor", new Color(.36f, .31f, .32f), .02f, .15f) : Existing("Skyway Cloud"),
                Existing(land), track == 2 ? Existing("Magma Surface") : Make("Plating", trim * .7f, .3f, .36f)
            };
        }

        private static void ApplyDeckPanels(Material drive)
        {
            const string textureDir = CircuitRefinement.Root + "Art/Textures";
            const string albedo = textureDir + "/Circuit deck grain.png";
            const string height = textureDir + "/Circuit deck relief.png";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(albedo) == null) WritePanelTexture(albedo, false);
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(height) == null) WritePanelTexture(height, true);
            drive.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(albedo));
            drive.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(height));
            drive.SetTextureScale("_BaseMap", new Vector2(.34f, .24f));
            drive.SetFloat("_BumpScale", .31f);
            drive.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(drive);
        }

        private static void WritePanelTexture(string asset, bool normal)
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
            var colors = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float grain = Mathf.PerlinNoise(x * .21f + 7, y * .7f);
                bool joint = y is 0 or 127 || x is 0 or 127;
                bool groove = y < 2 || y >= 126;
                float value = normal ? .57f + grain * .13f : .82f + grain * .13f;
                if (joint) value -= normal ? .12f : .075f;
                else if (groove) value += normal ? .03f : .015f;
                byte color = (byte)(Mathf.Clamp01(value) * 255);
                colors[y * size + x] = new Color32(color, color, color, 255);
            }
            texture.SetPixels32(colors);
            texture.Apply();
            File.WriteAllBytes(asset, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(asset);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 4;
            if (normal)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.convertToNormalmap = true;
                importer.heightmapScale = .4f;
            }
            importer.SaveAndReimport();
        }

        private static Color ColorFor(int track, bool accent)
        {
            if (accent) return track switch
            {
                1 => new Color(.70f, .19f, 1), 2 => new Color(.16f, .51f, 1),
                3 => new Color(1, .62f, .16f), _ => new Color(1, .55f, .13f)
            };
            return track switch
            {
                1 => new Color(.075f, .63f, 1), 2 => new Color(1, .28f, .08f),
                3 => new Color(.37f, .40f, 1), _ => new Color(.11f, .76f, 1)
            };
        }
    }
}
