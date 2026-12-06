using RaceBall.StageThree;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RaceBall.StageTwo
{
    public sealed class FrontEnd : MonoBehaviour
    {
        [SerializeField] private RectTransform mainFrame;
        [SerializeField] private Button singlePlayer, online, ranking, customize, settings;

        public static bool OpenTracksOnEntry { get; set; }
        public static bool OnlineLobbyOnEntry { get; set; }
        public static string OnlineActivityOnEntry { get; set; }
        private RectTransform secondary;
        private CanvasGroup home;
        private TMP_Text profile;
        private SettingsView settingsView;
        private OnlineMenuView onlineView;
        private RaceCatalog art;

        private void Start()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            art = RaceCatalog.Current;
            home = mainFrame.gameObject.AddComponent<CanvasGroup>();
            var banner = UiKit.Image("Race Ball Logo", mainFrame, Color.white, art.logo);
            banner.rectTransform.sizeDelta = new Vector2(740, 176);
            banner.rectTransform.anchoredPosition = new Vector2(0, 423);
            profile = UiKit.Label("", mainFrame, 704, 428, 375, 52, 32, TextAlignmentOptions.MidlineRight);
            profile.enableAutoSizing = true;
            profile.fontSizeMin = 21;
            profile.fontSizeMax = 32;
            Wire(singlePlayer, Tracks);
            Wire(online, OpenOnlineEntry);
            Wire(ranking, OpenOnlineQueue);
            Wire(customize, Customize);
            Wire(settings, Settings);
            Home(false);
            if (OpenTracksOnEntry) { OpenTracksOnEntry = false; Tracks(); }
            else if (OnlineLobbyOnEntry) { OnlineLobbyOnEntry = false; OpenOnlineLobby(); }
            else if (!string.IsNullOrEmpty(OnlineActivityOnEntry))
            {
                string activity = OnlineActivityOnEntry;
                OnlineActivityOnEntry = null;
                if (activity == "queue") OpenOnlineQueue();
                else if (activity == "ranked-wait") OpenRankedWaiting();
                else OpenOnlineBoard();
            }
        }

        private void Update()
        {
            if (secondary == null || SceneTransitionManager.Busy || Keyboard.current?.escapeKey.wasPressedThisFrame != true) return;
            if (settingsView != null && settingsView.ConsumeEscape()) return;
            if (onlineView != null) { onlineView.Escape(); return; }
            Home();
        }

        private static void Wire(Button button, UnityEngine.Events.UnityAction handler)
        {
            button.onClick.AddListener(() => { if (!SceneTransitionManager.Busy) { RaceAudio.Instance?.Click(); handler(); } });
        }

        private RectTransform Open(string name, Texture background, string title)
        {
            ClosePage();
            mainFrame.gameObject.SetActive(false);
            secondary = UiKit.Rect(name, mainFrame.parent, 0, 0, 0, 0);
            UiKit.Fill(secondary);
            var fit = secondary.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;
            UiKit.Background(secondary, background);
            if (!string.IsNullOrEmpty(title)) UiKit.Label(title, secondary, 0, 436, 1260, 92, 70, title: true);
            StartCoroutine(UiKit.Reveal(secondary.gameObject.AddComponent<CanvasGroup>(), .31f));
            return secondary;
        }

        private void Tracks()
        {
            RectTransform page = Open("TrackSelect", art.tracksBackground, "TRACK SELECT");
            Button first = null;
            for (int i = 0; i < art.tracks.Length; i++)
            {
                RaceCatalog.Track track = art.tracks[i];
                float x = i % 2 == 0 ? -303 : 303;
                float y = i < 2 ? 196 : -176;
                var card = UiKit.Card(track.title, track.card, page, x, y, 468, 345, () => SceneTransitionManager.Navigate(track.scene));
                if (i == 0) first = card;
            }
            UiKit.Button("BACK", page, 0, -452, 225, 60, () => Home());
            MenuFocus.OnNavigation(first);
        }

        private void Customize()
        {
            RectTransform page = Open("BallCustomization", art.customizationBackground, "BALL CUSTOMIZATION");
            page.gameObject.AddComponent<BallCustomizationView>().Build(page, () => Home());
        }

        private void Settings()
        {
            RectTransform page = Open("Settings", art.settingsBackground, "");
            settingsView = new SettingsView(this, page, () => Home(), false);
            settingsView.Build();
        }

        public void GoHome() => Home();
        public void OpenOnlineEntry() => OnlinePage("OnlineMultiplayerMenu", "ONLINE MULTIPLAYER", art.onlineBackground, "entry");
        public void OpenOnlineLobby() => OnlinePage("OnlineLobby", "ONLINE LOBBY", art.lobbyBackground, "lobby");
        public void OpenOnlineQueue() => OnlinePage("GlobalRankingLobby", "GLOBAL RANKING", art.lobbyBackground, "queue");
        public void OpenRankedWaiting() => OnlinePage("GlobalRankingWaiting", "GLOBAL RANKING", art.lobbyBackground, "ranked-wait");
        public void OpenOnlineBoard() => OnlinePage("GlobalRankingBoard", "GLOBAL RANKING", art.mainBackground, "board");

        private void OnlinePage(string name, string title, Texture background, string mode)
        {
            if (mode is "lobby" or "queue" or "ranked-wait") RaceAudio.Instance?.Lobby();
            else RaceAudio.Instance?.Menu();
            RectTransform page = Open(name, background, title);
            onlineView = page.gameObject.AddComponent<OnlineMenuView>();
            onlineView.Build(this, page, mode);
        }

        private void ClosePage()
        {
            settingsView?.Discard();
            settingsView = null;
            onlineView = null;
            if (secondary == null) return;
            secondary.gameObject.SetActive(false);
            Destroy(secondary.gameObject);
            secondary = null;
        }

        private void Home(bool animate = true)
        {
            ClosePage();
            RaceAudio.Instance?.Menu();
            mainFrame.gameObject.SetActive(true);
            profile.text = RaceSave.DisplayName;
            if (animate) StartCoroutine(UiKit.Reveal(home));
            MenuFocus.OnNavigation(singlePlayer);
        }
    }
}

