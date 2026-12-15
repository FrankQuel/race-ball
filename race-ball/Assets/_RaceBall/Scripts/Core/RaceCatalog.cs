using System;
using TMPro;
using UnityEngine;
using UnityEngine.Audio;

namespace RaceBall.StageTwo
{
    [CreateAssetMenu(menuName = "Race Ball/Race Catalog")]
    public sealed class RaceCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Track
        {
            public string scene;
            public string title;
            public Sprite card;
            public AudioClip music;
        }

        [Serializable]
        public sealed class Skin
        {
            public string title;
            public string requirement;
            public string description;
            public Sprite thumbnail;
            public GameObject visual;
        }

        public Texture2D mainBackground, tracksBackground, customizationBackground, settingsBackground, onlineBackground, lobbyBackground;
        public Sprite logo, timer, panelChrome;
        public Sprite[] countdown;
        public Track[] tracks;
        public Skin[] skins;
        public TMP_FontAsset titleFont, menuFont, timerFont;
        public AudioClip menuMusic, raceMusic, clickSound, countdownSound, goSound, finishSound;

        public AudioClip lobbyMusic, resultsMusic, awardsMusic;
        public AudioMixer mixer;
        [Range(0f, 1f)] public float pauseMusicLevel = .7f;

        private static RaceCatalog instance;
        public static RaceCatalog Current => instance != null ? instance : instance = Resources.Load<RaceCatalog>("RaceCatalog");

        public int TrackIndex(string scene) => Array.FindIndex(tracks, track => track.scene == scene);
    }
}
