using System.Collections.Generic;
using System.Linq;
using RaceBall.StageTwo;
using UnityEngine;
using UnityEngine.Rendering;

namespace RaceBall.StageThree
{
    public sealed class AwardsCeremony : MonoBehaviour
    {
        private sealed class Podium
        {
            public Transform stage, ball;
            public Light spotlight;
            public float delay;
        }

        private readonly List<Podium> podiums = new();
        private readonly List<Material> materials = new();
        private readonly List<Transform> confetti = new();
        private OnlineGame session;
        private Camera view;
        private RectTransform frame;
        private RematchView rematch;
        private float opened;
        private static readonly Color Gold = new(1f, .71f, .26f);
        private static readonly Color Silver = new(.72f, .88f, 1f);
        private static readonly Color Bronze = new(.95f, .46f, .23f);

        private void Start()
        {
            session = OnlineGame.Existing;
            if (session?.Room == null || !session.Room.ranked)
            {
                SceneTransitionManager.Navigate("MainMenu");
                return;
            }

            opened = Time.unscaledTime;
            NetworkTrack.SetCursor(false);
            BuildStage();
            BuildStandings(session.Room);
            PaintStage();
            RaceAudio.Instance?.Awards();
        }

        private void BuildStage()
        {
            var camera = new GameObject("Podium Camera");
            camera.transform.SetParent(transform);
            view = camera.AddComponent<Camera>();
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(.018f, .032f, .075f);
            view.fieldOfView = 41;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.42f, .52f, .73f);

            Light key = new GameObject("Podium key light").AddComponent<Light>();
            key.transform.SetParent(transform);
            key.transform.rotation = Quaternion.Euler(45, -24, 0);
            key.type = LightType.Directional;
            key.intensity = 1.3f;
            key.color = new Color(.79f, .88f, 1f);

            Material deck = Surface(new Color(.082f, .14f, .25f), .32f);
            Material rails = Surface(new Color(.12f, .68f, 1f), .35f, .9f);
            Shape("Arena deck", PrimitiveType.Cylinder, new Vector3(0, -.24f, 0), new Vector3(21, .24f, 15), deck, transform);
            for (int i = -5; i <= 5; i++)
            {
                float x = i * 1.65f;
                float y = Mathf.Abs(i) * .2f + 1.8f;
                Transform pillar = Shape("Arena column", PrimitiveType.Cube, new Vector3(x, y / 2f, 4.4f),
                    new Vector3(.42f, y, .55f), deck, transform);
                Shape("Column light", PrimitiveType.Cube, new Vector3(0, 0, -.55f),
                    new Vector3(.2f, .9f, .055f), rails, pillar);
            }
            for (int i = -2; i <= 2; i++)
            {
                Shape("Floor light", PrimitiveType.Cube, new Vector3(i * 1.55f, .018f, -2.55f),
                    new Vector3(.85f, .035f, .055f), rails, transform);
            }
        }

        private void BuildStandings(RaceRoom room)
        {
            UiKit.Events();
            frame = UiKit.ScreenFrame("Awards Ceremony", 20);
            UiKit.Label("CHAMPIONSHIP PODIUM", frame, 0, 439, 1425, 112, 84, title: true);
            var standings = RaceStandings.Score(room, true);
            int[] drawOrder = { 1, 0, 2 };
            for (int i = 0; i < drawOrder.Length; i++)
            {
                int index = drawOrder[i];
                bool valid = index < standings.Length && standings[index].completed;
                var result = valid ? standings[index] : default;
                int place = valid ? result.place : 0;
                Color award = place switch { 1 => Gold, 2 => Silver, 3 => Bronze, _ => new Color(.2f, .32f, .49f) };
                Vector3 anchor = new((i - 1) * 2.65f, 0, i == 1 ? -.36f : .22f);
                var pedestal = new GameObject("Podium " + (i + 1)).transform;
                pedestal.SetParent(transform);
                pedestal.position = anchor;
                float height = place switch { 1 => 1.76f, 2 => 1.42f, 3 => 1.12f, _ => .52f };
                Shape("Metal pedestal", PrimitiveType.Cylinder, new Vector3(0, height / 2, 0),
                    new Vector3(2.28f, height / 2, 1.88f), Surface(award * .32f, .56f), pedestal);
                Shape("Medal light", PrimitiveType.Cylinder, new Vector3(0, height, 0),
                    new Vector3(2.3f, .055f, 1.9f), Surface(award, .62f, valid ? .6f : 0), pedestal);
                var spot = new GameObject("Winner spotlight").AddComponent<Light>();
                spot.transform.SetParent(transform);
                spot.transform.position = anchor + new Vector3(-.8f, 4.8f, -3.1f);
                spot.transform.LookAt(anchor + Vector3.up * height);
                spot.type = LightType.Spot;
                spot.color = award;
                spot.range = 9;
                spot.spotAngle = 38;
                spot.intensity = 0;
                var podium = new Podium { stage = pedestal, spotlight = spot, delay = index * .22f };
                podiums.Add(podium);
                float x = (i - 1) * 455;
                var label = UiKit.Panel("Podium result", frame, x, -335, 425, 144);
                UiKit.Label(valid ? $"#{place}  {result.member.name}" : "—", label, 0, 27, 401, 58, 40, color: award, title: true);
                if (place == 1)
                    UiKit.Label("CHAMPION", frame, x, 314, 410, 49, 33, color: Gold, title: true);
                UiKit.Label(valid ? $"{RacePresentation.Format(result.total)}    +{RaceStandings.Points(place)} PTS" : "NO FINISHER",
                    label, 0, -33, 400, 49, 25, color: UiKit.Subtle, digits: valid);
                if (!valid) continue;

                GameObject visual = RaceCatalog.Current.skins[result.member.skin].visual;
                if (visual != null)
                {
                    podium.ball = Instantiate(visual, pedestal, false).transform;
                    podium.ball.localPosition = new Vector3(0, height + .83f, 0);
                    podium.ball.localScale = Vector3.one * 1.38f;
                }
            }

            if (standings.Any(result => result.completed))
            {
                Material cyan = Surface(new Color(.07f, .78f, 1f), .38f, .8f);
                Material gold = Surface(Gold, .46f, .66f);
                for (int i = 0; i < 30; i++)
                    confetti.Add(Shape("Celebration light", PrimitiveType.Cube, Vector3.zero,
                        new Vector3(.07f, .14f, .028f), i % 3 == 0 ? gold : cyan, transform));
            }

            string[] dnf = standings.Where(result => !result.completed).Select(result => result.member.name).ToArray();
            if (dnf.Length > 0)
                UiKit.Label("DNF   " + string.Join("  /  ", dnf), frame, 0, -447, 1450, 57, 30, color: UiKit.Subtle);

            int reward = session.LocalPlayer?.unlockedReward ?? 0;
            if (reward > 0)
                UiKit.Label("BALL UNLOCKED   " + RaceCatalog.Current.skins[reward].title.ToUpperInvariant(),
                    frame, 0, -480, 1390, 58, 36, color: UiKit.Amber, title: true);
        }

        private void Update()
        {
            if (frame == null || session.Room == null) return;
            PaintStage();
            if (session.Room.phase != SessionPhase.Vote) return;
            rematch ??= new RematchView(frame, session);
            rematch.Update();
        }

        private void PaintStage()
        {
            float age = Time.unscaledTime - opened;
            float travel = Mathf.SmoothStep(0, 1, Mathf.Clamp01(age / 3f));
            view.transform.position = Vector3.Lerp(new Vector3(-2.1f, 3.8f, -12.7f), new Vector3(0, 3.4f, -11.9f), travel);
            view.transform.LookAt(new Vector3(0, 1.38f, .2f));
            for (int i = 0; i < confetti.Count; i++)
            {
                Transform particle = confetti[i];
                float elapsed = age - 1.9f - i * .047f;
                bool visible = elapsed >= 0 && elapsed < 3.1f;
                if (particle.gameObject.activeSelf != visible) particle.gameObject.SetActive(visible);
                if (!visible) continue;
                float angle = i * 2.4f;
                float arc = elapsed * .65f;
                particle.localPosition = new Vector3(Mathf.Cos(angle) * (1.3f + arc), 3.8f + 1.3f * elapsed - .62f * elapsed * elapsed,
                    .6f + Mathf.Sin(angle) * (1.1f + arc));
                particle.localRotation = Quaternion.Euler(i * 22, elapsed * 135, i * 37 + elapsed * 95);
            }
            foreach (var podium in podiums)
            {
                float reveal = Mathf.SmoothStep(0, 1, Mathf.Clamp01((age - podium.delay) / 1.3f));
                Vector3 position = podium.stage.position;
                position.y = Mathf.Lerp(-2f, 0, reveal);
                podium.stage.position = position;
                podium.spotlight.intensity = Mathf.Lerp(0f, 8f, reveal);
                if (podium.ball != null) podium.ball.localRotation = Quaternion.Euler(8, age * 24f, 0);
            }
        }

        private Material Surface(Color color, float metal, float light = 0)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            color.a = 1;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metal);
            material.SetFloat("_Smoothness", .5f);
            if (light > 0)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * light);
            }
            materials.Add(material);
            return material;
        }

        private static Transform Shape(string name, PrimitiveType primitive, Vector3 position, Vector3 scale, Material material, Transform parent)
        {
            var item = GameObject.CreatePrimitive(primitive);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.localPosition = position;
            item.transform.localScale = scale;
            item.GetComponent<Collider>().enabled = false;
            item.GetComponent<Renderer>().sharedMaterial = material;
            return item.transform;
        }

        private void OnDestroy()
        {
            if (frame != null) Destroy(frame.parent.gameObject);
            foreach (Material material in materials) Destroy(material);
        }
    }
}
