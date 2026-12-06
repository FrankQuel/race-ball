using System;
using System.IO;
using System.Linq;
using System.Reflection;
using RaceBall.StageThree;
using RaceBall.StageTwo;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace RaceBall.EditorTools
{
    public static class PhaseFiveSetup
    {
        private const string Root = "Assets/_RaceBall/";
        private const string AwardsScene = Root + "Scenes/Menus/AwardsCeremony.unity";
        private static readonly string[] Groups = { "Music", "SFX", "UI", "Ambience" };
        private static readonly string[] States = { "Menu", "Lobby", "Countdown", "Racing", "Paused", "Results", "Awards" };

        [MenuItem("Race Ball/Configure Final Audio and Awards")]
        public static void Configure()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<RaceCatalog>(Root + "Resources/RaceCatalog.asset");
            catalog.menuMusic = Music("Main Music", "Menus");
            for (int track = 0; track < catalog.tracks.Length; track++)
                catalog.tracks[track].music = Music("Pista " + (track + 1), "Tracks");
            catalog.raceMusic = null;
            catalog.lobbyMusic = Music("Sala de espera-lobby", "Lobby");
            catalog.resultsMusic = Music("Resultados", "Results");
            catalog.awardsMusic = Music("Resultados posicion", "Awards");
            catalog.mixer = Mixer();
            EditorUtility.SetDirty(catalog);
            EnsureAwards();
            EditorPrefs.SetString("RaceBall.Environment", "production");
            AssetDatabase.SaveAssets();
            Debug.Log("RACE BALL PHASE 5 CONTENT CONFIGURED");
        }

        private static string Folder(string parent, string name)
        {
            string path = parent + "/" + name;
            if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, name);
            return path;
        }

        private static AudioClip Music(string name, string family)
        {
            string target = Folder(Root + "Audio/Music", family) + "/" + name + ".wav";
            if (!File.Exists(target))
            {
                string error = AssetDatabase.MoveAsset("Assets/" + name + ".wav", target);
                if (error.Length != 0) throw new IOException(error);
            }

            var importer = (AudioImporter)AssetImporter.GetAtPath(target);
            var platform = importer.defaultSampleSettings;
            platform.loadType = AudioClipLoadType.Streaming;
            platform.compressionFormat = AudioCompressionFormat.Vorbis;
            platform.quality = .8f;
            importer.defaultSampleSettings = platform;
            importer.forceToMono = false;
            importer.loadInBackground = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<AudioClip>(target);
        }

        private static AudioMixer Mixer()
        {
            string path = Folder(Root + "Audio", "Mixers") + "/RaceBall.mixer";
            var existing = AssetDatabase.LoadAssetAtPath<AudioMixer>(path);
            if (existing != null && Groups.All(g => existing.FindMatchingGroups(g).Length > 0)
                && States.All(state => existing.FindSnapshot(state) != null)) return existing;
            if (existing != null) AssetDatabase.DeleteAsset(path);

            Type type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("UnityEditor.Audio.AudioMixerController"))
                .First(value => value != null);
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var mixer = (AudioMixer)type.GetMethod("CreateMixerControllerAtPath", Flags).Invoke(null, new object[] { path });
            var master = (AudioMixerGroup)type.GetProperty("masterGroup", Flags).GetValue(mixer);
            foreach (string name in Groups)
            {
                var group = (AudioMixerGroup)type.GetMethod("CreateNewGroup", Flags).Invoke(mixer, new object[] { name, false });
                type.GetMethod("AddChildToParent", Flags).Invoke(mixer, new object[] { group, master });
                EditorUtility.SetDirty(group);
            }
            EditorUtility.SetDirty(master);

            var snapshotsProperty = type.GetProperty("snapshots", Flags);
            var original = (Array)snapshotsProperty.GetValue(mixer);
            var snapshots = Array.CreateInstance(original.GetType().GetElementType(), States.Length);
            var baseline = (AudioMixerSnapshot)original.GetValue(0);
            for (int i = 0; i < States.Length; i++)
            {
                var snapshot = i == 0 ? baseline : (AudioMixerSnapshot)Activator.CreateInstance(
                    baseline.GetType(), Flags, null, new object[] { mixer }, null);
                if (i > 0) AssetDatabase.AddObjectToAsset(snapshot, mixer);
                snapshot.name = States[i];
                snapshots.SetValue(snapshot, i);
                EditorUtility.SetDirty(snapshot);
            }
            snapshotsProperty.SetValue(mixer, snapshots);
            EditorUtility.SetDirty(mixer);
            AssetDatabase.SaveAssets();
            return mixer;
        }

        private static void EnsureAwards()
        {
            if (!File.Exists(AwardsScene))
            {
                var active = SceneManager.GetActiveScene();
                if (string.IsNullOrEmpty(active.path) && !active.isDirty)
                    EditorSceneManager.OpenScene(Root + "Scenes/Menus/MainMenu.unity");
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                var root = new GameObject("Awards Ceremony");
                SceneManager.MoveGameObjectToScene(root, scene);
                root.AddComponent<AwardsCeremony>();
                if (!EditorSceneManager.SaveScene(scene, AwardsScene)) throw new IOException("Awards scene could not be saved.");
                EditorSceneManager.CloseScene(scene, true);
            }

            if (EditorBuildSettings.scenes.All(scene => scene.path != AwardsScene))
                EditorBuildSettings.scenes = EditorBuildSettings.scenes.Append(new EditorBuildSettingsScene(AwardsScene, true)).ToArray();
        }
    }
}
