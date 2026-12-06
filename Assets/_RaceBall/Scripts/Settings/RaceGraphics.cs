using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace RaceBall.StageTwo
{
    public static class RaceGraphics
    {
        public static readonly FullScreenMode[] Modes = { FullScreenMode.Windowed, FullScreenMode.FullScreenWindow, FullScreenMode.ExclusiveFullScreen };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Load()
        {
            if (RaceBall.StageThree.RaceEnvironment.Dedicated) return;
            SceneManager.sceneLoaded -= OnScene;
            SceneManager.sceneLoaded += OnScene;
            Apply(RaceSave.Data.settings, true);
        }

        private static Volume motionVolume;

        private static void OnScene(Scene scene, LoadSceneMode mode) => Apply(RaceSave.Data.settings, false);

        public static void Apply(RaceSave.Preferences preferences, bool display)
        {
            if (preferences.quality >= 0 && preferences.quality < QualitySettings.names.Length && QualitySettings.GetQualityLevel() != preferences.quality)
                QualitySettings.SetQualityLevel(preferences.quality, true);

            QualitySettings.vSyncCount = Mathf.Clamp(preferences.sync, 0, 1);
            Application.targetFrameRate = preferences.frameRate is 30 or 60 or 120 or 144 ? preferences.frameRate : -1;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
            {
                pipeline.shadowDistance = preferences.shadows switch { 0 => 0f, 1 => 34f, _ => 90f };
            }

            if (display && preferences.width > 0 && preferences.height > 0)
            {
                FullScreenMode mode = preferences.displayMode >= 0 && preferences.displayMode < Modes.Length
                    ? Modes[preferences.displayMode] : Screen.fullScreenMode;
                Screen.SetResolution(preferences.width, preferences.height, mode);
            }
            else if (display && preferences.displayMode >= 0 && preferences.displayMode < Modes.Length)
            {
                Screen.SetResolution(Screen.width, Screen.height, Modes[preferences.displayMode]);
            }

            foreach (Camera camera in Object.FindObjectsByType<Camera>())
            {
                if (camera.targetTexture != null || !camera.TryGetComponent(out UniversalAdditionalCameraData urp)) continue;
                urp.antialiasing = (AntialiasingMode)Mathf.Clamp(preferences.antialiasing, 0, 2);
            }
            if (RaceCatalog.Current != null && RaceCatalog.Current.TrackIndex(SceneManager.GetActiveScene().name) >= 0)
            {
                if (motionVolume == null)
                {
                    motionVolume = new GameObject("Race graphics overrides").AddComponent<Volume>();
                    motionVolume.isGlobal = true;
                    motionVolume.priority = 10;
                    motionVolume.profile = ScriptableObject.CreateInstance<VolumeProfile>();
                    motionVolume.profile.Add<MotionBlur>(false);
                }
                if (motionVolume.profile.TryGet(out MotionBlur motion))
                    motion.intensity.Override(preferences.motionBlur ? .22f : 0f);
            }
            foreach (Volume volume in Object.FindObjectsByType<Volume>())
            {
                if (volume.sharedProfile != null && volume.sharedProfile.Has<Bloom>() && volume.profile.TryGet(out Bloom bloom))
                    bloom.active = preferences.bloom;
            }
        }
    }
}
