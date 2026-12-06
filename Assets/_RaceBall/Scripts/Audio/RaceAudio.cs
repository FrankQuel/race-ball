using UnityEngine;
using UnityEngine.SceneManagement;

namespace RaceBall.StageTwo
{
    public sealed class RaceAudio : MonoBehaviour
    {
        public static RaceAudio Instance { get; private set; }
        private AudioSource music, fading, effects, ui;
        private AudioClip selected;
        private float fade, duck = 1f;
        private bool paused;
        private RaceSave.Preferences settings;
        public AudioClip PlayingCue => selected;
        private AudioListener menuListener;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (RaceBall.StageThree.RaceEnvironment.Dedicated || Instance != null || RaceCatalog.Current == null) return;
            var root = new GameObject("Race Ball Audio");
            DontDestroyOnLoad(root);
            Instance = root.AddComponent<RaceAudio>();
        }

        private void Awake()
        {
            music = Source(true, "Music");
            fading = Source(true, "Music");
            effects = Source(false, "SFX");
            ui = Source(false, "UI");
            menuListener = gameObject.AddComponent<AudioListener>();
            SceneManager.sceneLoaded += SceneLoaded;
            Apply(RaceSave.Data.settings);
            SwitchMusic(SceneManager.GetActiveScene());
        }

        private AudioSource Source(bool loop, string channel)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0;
            var groups = RaceCatalog.Current.mixer?.FindMatchingGroups(channel);
            if (groups?.Length > 0) source.outputAudioMixerGroup = groups[0];
            return source;
        }

        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) SwitchMusic(scene);
        }

        private void SwitchMusic(Scene scene)
        {
            bool track = RaceCatalog.Current.TrackIndex(scene.name) >= 0;
            menuListener.enabled = !track;
            paused = false;
            if (track || scene.name == "AwardsCeremony") CountdownSilence();
            else Menu();
        }

        public void Apply(RaceSave.Preferences preferences)
        {
            settings = preferences;
            AudioListener.volume = preferences.mute ? 0f : preferences.master;
            RefreshLevels();
        }

        public void Menu() => Select(RaceCatalog.Current.menuMusic, "Menu");
        public void Lobby() => Select(RaceCatalog.Current.lobbyMusic, "Lobby");
        public void StartRace(int track) => Select(RaceCatalog.Current.tracks[track].music ?? RaceCatalog.Current.raceMusic, "Racing");
        public void Results() => Select(RaceCatalog.Current.resultsMusic, "Results");
        public void Awards() => Select(RaceCatalog.Current.awardsMusic, "Awards");

        public void Pause(bool value)
        {
            paused = value;
            Snapshot(paused ? "Paused" : selected == null ? "Countdown" : "Racing", .22f);
        }

        public void CountdownSilence()
        {
            selected = null;
            music.Stop();
            fading.Stop();
            music.clip = fading.clip = null;
            paused = false;
            fade = 1;
            Snapshot("Countdown", .1f);
        }

        private void Snapshot(string state, float seconds) =>
            RaceCatalog.Current.mixer?.FindSnapshot(state)?.TransitionTo(seconds);

        private void Select(AudioClip clip, string state)
        {
            paused = false;
            Snapshot(state, .28f);
            if (selected == clip) return;
            selected = clip;
            fading.Stop();
            (music, fading) = (fading, music);
            music.clip = clip;
            fade = 0f;
            RefreshLevels();
            if (clip != null) music.Play();
        }

        private void Update()
        {
            fade = Mathf.MoveTowards(fade, 1f, Time.unscaledDeltaTime / .38f);
            duck = Mathf.MoveTowards(duck, paused ? RaceCatalog.Current.pauseMusicLevel : 1f, Time.unscaledDeltaTime * 2f);
            if (fade >= 1f && fading.isPlaying) fading.Stop();
            RefreshLevels();
        }

        private void RefreshLevels()
        {
            if (settings == null) return;
            music.volume = settings.music * duck * fade;
            fading.volume = settings.music * duck * (1 - fade);
            effects.volume = settings.effects * (paused ? .45f : 1f);
            ui.volume = settings.ui;
        }

        public void Click() => Play(ui, RaceCatalog.Current.clickSound);
        public void Countdown(bool isGo) => Play(effects, isGo ? RaceCatalog.Current.goSound : RaceCatalog.Current.countdownSound);
        public void Finish() => Play(effects, RaceCatalog.Current.finishSound);
        private static void Play(AudioSource source, AudioClip clip) { if (clip != null) source.PlayOneShot(clip); }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            if (Instance == this) Instance = null;
        }
    }
}
