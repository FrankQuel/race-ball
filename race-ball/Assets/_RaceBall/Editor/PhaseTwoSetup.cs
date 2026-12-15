using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RaceBall.StageTwo.Editor
{
    internal static class PhaseTwoSetup
    {
        private const string Root = "Assets/_RaceBall/";
        private static readonly string[] TrackNames = { "Neon Skyway", "Cyber City", "Volcanic Tech Arena", "Cosmic Circuit" };
        private static readonly string[] ThumbnailNames = { "Default", "01_Neon_Skyway", "02_Cyber_City", "03_Volcanic_Tech_Arena",
            "04_Cosmic_Circuit", "05_Online_Multiplayer", "06_Global_Ranking", "07_Global_Ranking_Champion", "08_Global_Ranking_Triple_Champion" };

        [MenuItem("Race Ball/Build Interface Catalog")]
        public static void Configure()
        {
            foreach (string file in new[] { "Main menu", "Neon Skyway Track Select", "Ball Customization", "Futuristic Sci-Fi Settings Interface Frame" })
                MoveImage(file, "UI/Backgrounds", false);
            foreach (string file in TrackNames) MoveImage(file, "UI/TrackCards", true);
            foreach (string file in ThumbnailNames.Skip(1)) MoveImage(file, "UI/BallPreviews", true);
            foreach (string file in new[] { "3", "2", "1", "GO" }) MoveImage(file, "UI/Countdown", true);
            MoveImage("Marca de cronometro", "UI/HUD", true);
            MoveImage("Lamina de referencia tipografica", "UI/StyleReferences", false);
            ConfigureImage(Root + "UI/Backgrounds/RaceBallLogo.png", true);
            ConfigureImage(Root + "UI/HUD/Interface Panel.png", true);

            const string path = Root + "Resources/RaceCatalog.asset";
            Folder(Root + "Resources");
            RaceCatalog art = AssetDatabase.LoadAssetAtPath<RaceCatalog>(path);
            if (art == null) { art = ScriptableObject.CreateInstance<RaceCatalog>(); AssetDatabase.CreateAsset(art, path); }
            art.mainBackground = Texture("Main menu");
            art.tracksBackground = Texture("Neon Skyway Track Select");
            art.customizationBackground = Texture("Ball Customization");
            art.settingsBackground = Texture("Futuristic Sci-Fi Settings Interface Frame");
            art.logo = Sprite("UI/Backgrounds/RaceBallLogo");
            art.timer = Sprite("UI/HUD/Marca de cronometro");
            art.panelChrome = Sprite("UI/HUD/Interface Panel");
            art.countdown = new[] { Sprite("UI/Countdown/3"), Sprite("UI/Countdown/2"), Sprite("UI/Countdown/1"), Sprite("UI/Countdown/GO") };
            art.tracks = TrackNames.Select((title, i) => new RaceCatalog.Track { scene = "Track" + (i + 1).ToString("00"), title = title, card = Sprite("UI/TrackCards/" + title) }).ToArray();
            art.titleFont = Font("Title", "barlowcondensed/BarlowCondensed-BoldItalic");
            art.menuFont = Font("Menu", "barlow/Barlow-SemiBold");
            art.timerFont = Font("Timer", "ibmplexmono/IBMPlexMono-SemiBold");
            art.menuMusic = Clip("Music/Hangar");
            art.raceMusic = Clip("Music/Velocity");
            art.clickSound = Clip("SFX/Select");
            art.countdownSound = Clip("SFX/Countdown");
            art.goSound = Clip("SFX/Go");
            art.finishSound = Clip("SFX/Finish");

            GameObject[] visuals = SkinAuthoring.Generate();
            string[] skinNames = { "Default", "Neon Skyway", "Cyber City", "Volcanic Tech Arena", "Cosmic Circuit",
                "Online Multiplayer", "Global Ranking", "Ranking Champion", "Triple Champion" };
            string[] goals = { "Available from the start", "Complete Neon Skyway", "Complete Cyber City", "Complete Volcanic Tech Arena",
                "Complete Cosmic Circuit", "Participate in a verified online race", "Participate in Global Ranking",
                "Finish first in Global Ranking once", "Finish first in Global Ranking three times" };
            string[] details = { "Conductive alloy with electric blue seams.", "White ceramic, brushed alloy and cyan channels.",
                "Violet plates and cyan city circuitry.", "Obsidian armor with molten vents.",
                "Stellar plates with intersecting gold orbits.", "Turquoise and red currents on graphite.",
                "Brushed titanium with emerald routing.", "Gold and white enamel with an amber crown.",
                "Iridescent platinum and three gold championship bands." };
            CaptureDefault(visuals[0]);
            art.skins = skinNames.Select((title, i) => new RaceCatalog.Skin
            {
                title = title, requirement = goals[i], description = details[i],
                thumbnail = Sprite("UI/BallPreviews/" + ThumbnailNames[i]), visual = visuals[i]
            }).ToArray();
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssets();

            HookMainMenu(art);
            Validate(art);
            EditorSceneManager.OpenScene(Root + "Scenes/Menus/TitleScreen.unity");
            AssetDatabase.SaveAssets();
            Debug.Log("RACEBALL PHASE TWO ASSETS READY");
        }

        private static Texture2D Texture(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "UI/Backgrounds/" + name + ".png");
        private static Sprite Sprite(string resource) => AssetDatabase.LoadAssetAtPath<Sprite>(Root + resource + ".png");
        private static AudioClip Clip(string resource) => AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "Audio/" + resource + ".wav");

        internal static void Folder(string folder)
        {
            folder = folder.Replace((char)92, '/');
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder);
            if (!AssetDatabase.IsValidFolder(parent.Replace((char)92, '/'))) Folder(parent);
            AssetDatabase.CreateFolder(parent.Replace((char)92, '/'), Path.GetFileName(folder));
        }

        private static void MoveImage(string file, string destination, bool sprite)
        {
            Folder(Root + destination);
            string oldPath = "Assets/" + file + ".png";
            string newPath = Root + destination + "/" + file + ".png";
            if (File.Exists(oldPath))
            {
                string result = AssetDatabase.MoveAsset(oldPath, newPath);
                if (!string.IsNullOrEmpty(result)) throw new IOException(result);
            }
            ConfigureImage(newPath, sprite);
        }

        private static void ConfigureImage(string path, bool sprite)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new IOException("Missing artwork " + path);
            importer.textureType = sprite ? TextureImporterType.Sprite : TextureImporterType.Default;
            if (sprite)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100;
                importer.spritePivot = new Vector2(.5f, .5f);
                if (path.EndsWith("Interface Panel.png", StringComparison.Ordinal)) importer.spriteBorder = new Vector4(30, 30, 30, 30);
            }
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.alphaIsTransparency = sprite;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = sprite && (path.Contains("BallPreviews") || path.Contains("Countdown")) ? 1024 : 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }

        private static TMP_FontAsset Font(string name, string relative)
        {
            string path = Root + "UI/Fonts/" + name + " Font.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing != null) return existing;
            UnityEngine.Font source = AssetDatabase.LoadAssetAtPath<UnityEngine.Font>(Root + "UI/Fonts/" + relative + ".ttf");
            if (source == null) throw new IOException("Missing source font " + relative);
            var asset = TMP_FontAsset.CreateFontAsset(source, 72, 8, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            asset.name = name + " Font";
            AssetDatabase.CreateAsset(asset, path);
            asset.TryAddCharacters("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 :.!?+-—×/áéíóúüñÁÉÍÓÚÜÑ›⌄•%");
            asset.atlasTexture.name = name + " Atlas";
            asset.material.name = name + " SDF";
            AssetDatabase.AddObjectToAsset(asset.atlasTexture, asset);
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static void HookMainMenu(RaceCatalog art)
        {
            var scene = EditorSceneManager.OpenScene(Root + "Scenes/Menus/MainMenu.unity");
            RectTransform frame = GameObject.Find("Artwork Frame").GetComponent<RectTransform>();
            var oldBackground = frame.Find("Race Ball Artwork").GetComponent<RawImage>();
            oldBackground.texture = art.mainBackground;
            oldBackground.color = Color.white;
            frame.Find("Menu Tint").gameObject.SetActive(false);
            var frontend = Object.FindAnyObjectByType<FrontEnd>();
            if (frontend == null) frontend = new GameObject("Race Ball Front End").AddComponent<FrontEnd>();
            var serialized = new SerializedObject(frontend);
            serialized.FindProperty("mainFrame").objectReferenceValue = frame;
            string[] properties = { "singlePlayer", "online", "ranking", "customize", "settings" };
            string[] names = { "SinglePlayer", "OnlineMultiplayer", "GlobalRanking", "BallCustomization", "Settings" };
            for (int i = 0; i < names.Length; i++)
            {
                Button card = frame.Find(names[i] + " Button").GetComponent<Button>();
                serialized.FindProperty(properties[i]).objectReferenceValue = card;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static void CaptureDefault(GameObject prefab)
        {
            const string path = Root + "UI/BallPreviews/Default.png";
            if (File.Exists(path)) return;
            var preview = new PreviewRenderUtility();
            try
            {
                preview.camera.transform.position = new Vector3(.12f, .09f, -2.8f);
                preview.camera.transform.LookAt(Vector3.zero);
                preview.camera.orthographic = true;
                preview.camera.orthographicSize = .68f;
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = Color.clear;
                preview.camera.allowHDR = false;
                preview.lights[0].intensity = 2.0f;
                preview.lights[0].transform.rotation = Quaternion.Euler(37, -38, 4);
                preview.lights[1].intensity = 1.2f;
                var model = Object.Instantiate(prefab);
                preview.AddSingleGO(model);
                preview.BeginPreview(new Rect(0, 0, 512, 512), GUIStyle.none);
                preview.Render(true);
                var rendered = (RenderTexture)preview.EndPreview();
                var previous = RenderTexture.active;
                RenderTexture.active = rendered;
                var texture = new Texture2D(512, 512, TextureFormat.RGBA32, false);
                texture.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
                texture.Apply();
                RenderTexture.active = previous;
                Color32[] pixels = texture.GetPixels32();
                int visible = 0;
                for (int y = 0; y < 512; y++)
                    for (int x = 0; x < 512; x++)
                    {
                        float radial = Vector2.Distance(new Vector2(x, y), new Vector2(255.5f, 255.5f));
                        int i = y * 512 + x;
                        pixels[i].a = (byte)Mathf.RoundToInt(255f * (1f - Mathf.InverseLerp(186f, 190f, radial)));
                        if (pixels[i].a > 0 && pixels[i].b > 25) visible++;
                    }
                texture.SetPixels32(pixels);
                texture.Apply();
                if (visible < 1200) throw new InvalidOperationException("Default ball preview did not render.");
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            finally
            {
                preview.Cleanup();
            }
            ConfigureImage(path, true);
        }

        private static void Validate(RaceCatalog art)
        {
            if (art.logo == null || art.timer == null || art.panelChrome == null || art.mainBackground == null || art.tracksBackground == null
                || art.customizationBackground == null || art.settingsBackground == null || art.countdown.Any(x => x == null)
                || art.tracks.Any(track => track.card == null)
                || art.skins.Any(skin => skin.thumbnail == null || skin.visual == null || skin.visual.GetComponentInChildren<Collider>() != null)
                || art.menuFont == null || art.titleFont == null || art.timerFont == null
                || art.menuMusic == null || art.raceMusic == null || art.countdownSound == null || art.goSound == null)
                throw new InvalidOperationException("Race Ball catalog contains an incomplete asset reference.");
        }
    }
}

