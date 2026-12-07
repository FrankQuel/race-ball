using RaceBall.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RaceBall.StageTwo
{
    public sealed class RacePresentation
    {
        private enum Overlay { None, Pause, Settings, Confirm, Results }
        private readonly TrackRace race;
        private readonly RaceCatalog art;
        private readonly string title;
        private RectTransform frame, overlay;
        private TMP_Text time, driver, checkpoint;
        private Image number;
        private SettingsView settings;
        private Overlay page;
        private int shownTime = -1, checkpointTotal;

        public RacePresentation(TrackRace race)
        {
            this.race = race;
            art = RaceCatalog.Current;
            title = race.TrackIndex >= 0 ? art.tracks[race.TrackIndex].title : race.gameObject.scene.name;
        }

        public void Build()
        {
            UiKit.Events();
            frame = UiKit.ScreenFrame("Race HUD", 15);
            UiKit.Label(title.ToUpperInvariant(), frame, -564, 456, 641, 68, 45, TextAlignmentOptions.MidlineLeft, title: true);
            driver = UiKit.Label("", frame, -564, 408, 641, 49, 28, TextAlignmentOptions.MidlineLeft, UiKit.Cyan);
            RefreshDriver();
            checkpointTotal = Object.FindObjectsByType<TrackGate>().CountCheckpoints();
            if (checkpointTotal > 0)
                checkpoint = UiKit.Label("", frame, -620, 356, 523, 40, 24, TextAlignmentOptions.MidlineLeft);
            SetCheckpoint(0);
            var timer = UiKit.Image("Chronometer frame", frame, Color.white, art.timer);
            timer.rectTransform.anchoredPosition = new Vector2(666, 434);
            timer.rectTransform.sizeDelta = new Vector2(431, 143);
            time = UiKit.Label("", frame, 666, 436, 330, 58, 47, digits: true);
            SetTime(0);
            UiKit.Label("ESC   PAUSE", frame, 756, -478, 235, 43, 26, color: UiKit.Subtle);
            number = UiKit.Image("Countdown artwork", frame, Color.white);
            number.preserveAspect = true;
            number.rectTransform.anchoredPosition = new Vector2(0, 76);
            number.rectTransform.sizeDelta = new Vector2(620, 620);
            number.enabled = false;
        }

        public void RefreshDriver() => driver.text = RaceSave.DisplayName;
        public void SetCheckpoint(int index)
        {
            if (checkpoint != null) checkpoint.text = $"CHECKPOINT  {index} / {checkpointTotal}";
        }

        public void ShowMissingCheckpoint(int next)
        {
            if (checkpoint != null) checkpoint.text = $"MISSED CHECKPOINT {next} / {checkpointTotal}";
        }

        public static string Format(int milliseconds) =>
            $"{milliseconds / 60000:00}:{milliseconds / 1000 % 60:00}.{milliseconds % 1000:000}";

        public void SetTime(int value)
        {
            if (shownTime == value) return;
            shownTime = value;
            time.text = Format(value);
        }

        public void Countdown(int value, float progress)
        {
            int index = value == 0 ? 3 : 3 - Mathf.Clamp(value, 1, 3);
            number.sprite = art.countdown[index];
            number.enabled = progress < 1f;
            float enter = Mathf.Clamp01(progress * 14f);
            float exit = 1f - Mathf.InverseLerp(.73f, 1f, progress);
            number.color = new Color(1f, 1f, 1f, enter * exit);
            float scale = (value == 0 ? 1.16f : 1f) * Mathf.Lerp(1.13f, .99f, Mathf.SmoothStep(0f, 1f, progress * 4f));
            number.rectTransform.localScale = Vector3.one * scale;
        }

        private RectTransform Layer(Overlay kind, string name)
        {
            HideOverlay();
            page = kind;
            overlay = UiKit.Rect(name, frame, 0, 0, 0, 0);
            UiKit.Fill(overlay);
            Image shade = UiKit.Image("Dimmed track", overlay, new Color(.007f, .022f, .060f, .69f));
            UiKit.Fill(shade.rectTransform);
            shade.raycastTarget = true;
            race.StartCoroutine(UiKit.Reveal(overlay.gameObject.AddComponent<CanvasGroup>(), .22f));
            return overlay;
        }

        public void HideOverlay(bool animate = false)
        {
            settings?.Discard();
            settings = null;
            if (overlay != null)
            {
                MenuFocus.OnNavigation(null);
                if (animate) race.StartCoroutine(Dismiss(overlay));
                else
                {
                    overlay.gameObject.SetActive(false);
                    Object.Destroy(overlay.gameObject);
                }
            }
            overlay = null;
            page = Overlay.None;
        }

        private static System.Collections.IEnumerator Dismiss(RectTransform leaving)
        {
            var group = leaving.GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            const float duration = .18f;
            for (float t = 0; t < duration && group != null; t += Time.unscaledDeltaTime)
            {
                group.alpha = 1f - Mathf.SmoothStep(0f, 1f, t / duration);
                yield return null;
            }
            if (leaving != null) Object.Destroy(leaving.gameObject);
        }

        public void ShowPause()
        {
            RectTransform root = Layer(Overlay.Pause, "Pause Menu");
            RectTransform pane = UiKit.Panel("Game Paused", root, 0, 0, 800, 692);
            UiKit.Label("GAME PAUSED", pane, 0, 268, 730, 81, 70, title: true);
            UiKit.Label(title.ToUpperInvariant() + "    /    " + RaceSave.DisplayName, pane, 0, 186, 730, 52, 34, color: UiKit.Cyan);
            UiKit.Label("ELAPSED " + Format(race.Elapsed) + "    /    BEST " + BestLabel(), pane, 0, 129, 730, 43, 27, digits: true);
            if (checkpointTotal > 0)
                UiKit.Label($"CHECKPOINT   {race.Checkpoint} / {checkpointTotal}", pane, 0, 81, 560, 41, 25, color: UiKit.Subtle);

            var resume = UiKit.Button("CONTINUE", pane, 0, 14, 430, 65, race.Resume, true);
            UiKit.Button("RESTART", pane, 0, -72, 430, 65, race.Restart);
            UiKit.Button("SETTINGS", pane, 0, -158, 430, 65, OpenSettings);
            UiKit.Button("EXIT", pane, 0, -244, 430, 65, ConfirmExit);
            MenuFocus.OnNavigation(resume);
        }

        private void OpenSettings()
        {
            RectTransform root = Layer(Overlay.Settings, "Paused Settings");
            settings = new SettingsView(race, root, ShowPause, true);
            settings.Build();
        }

        private void ConfirmExit()
        {
            RectTransform root = Layer(Overlay.Confirm, "Exit Confirmation");
            RectTransform pane = UiKit.Panel("Leave Race", root, 0, 0, 780, 380);
            UiKit.Label("LEAVE RACE?", pane, 0, 102, 700, 75, 60, title: true);
            UiKit.Label("Progress in this race will be lost.", pane, 0, 14, 700, 57, 35);
            var cancel = UiKit.Button("CANCEL", pane, -163, -100, 278, 64, ShowPause);
            UiKit.Button("EXIT TO MENU", pane, 163, -100, 278, 64, () => SceneTransitionManager.Navigate("MainMenu"), true);
            MenuFocus.OnNavigation(cancel);
        }

        public void Escape()
        {
            switch (page)
            {
                case Overlay.Settings:
                    if (!settings.ConsumeEscape()) ShowPause();
                    break;
                case Overlay.Confirm: ShowPause(); break;
                case Overlay.Pause: race.Resume(); break;
            }
        }

        public void ShowResults(int elapsed, RaceSave.Result result)
        {
            SetTime(elapsed);
            number.enabled = false;
            RectTransform root = Layer(Overlay.Results, "Race Results");
            RectTransform pane = UiKit.Panel("Race Completed", root, 0, 0, 1030, 682);
            UiKit.Label("RACE COMPLETED", pane, 0, 272, 930, 80, 76, title: true);
            UiKit.Label(title.ToUpperInvariant() + "    /    " + RaceSave.DisplayName, pane, 0, 199, 940, 50, 35, color: UiKit.Cyan);
            UiKit.Label(Format(elapsed), pane, 0, 116, 670, 95, 76, digits: true);
            UiKit.Label((result.personalBest ? "NEW PERSONAL BEST   " : "PERSONAL BEST   ") + Format(result.best),
                pane, 0, 45, 900, 46, 28, color: result.personalBest ? UiKit.Amber : UiKit.Text, digits: true);
            if (result.unlocked)
            {
                var skin = art.skins[race.TrackIndex + 1];
                Image preview = UiKit.Image(skin.title + " preview", pane, Color.white, skin.thumbnail);
                preview.rectTransform.anchoredPosition = new Vector2(-201, -106);
                preview.rectTransform.sizeDelta = new Vector2(206, 206);
                UiKit.Label("NEW BALL UNLOCKED", pane, 120, -75, 490, 56, 42, color: UiKit.Amber, title: true);
                UiKit.Label(skin.title, pane, 120, -133, 470, 48, 33);
            }
            var restart = UiKit.Button("RESTART", pane, -326, -256, 283, 65, race.Restart);
            UiKit.Button("TRACK SELECT", pane, 0, -256, 283, 65, () => ToMenu(true), true);
            UiKit.Button("MAIN MENU", pane, 326, -256, 283, 65, () => ToMenu(false));
            MenuFocus.OnNavigation(restart);
        }

        private static void ToMenu(bool trackSelect)
        {
            if (SceneTransitionManager.Navigate("MainMenu"))
                FrontEnd.OpenTracksOnEntry = trackSelect;
        }

        private string BestLabel()
        {
            if (race.TrackIndex < 0 || RaceSave.Data.best[race.TrackIndex] == 0) return "—";
            return Format(RaceSave.Data.best[race.TrackIndex]);
        }

        public void Dispose()
        {
            settings?.Discard();
            if (frame != null) Object.Destroy(frame.parent.gameObject);
        }
    }

    internal static class TrackGateCount
    {
        internal static int CountCheckpoints(this TrackGate[] gates)
        {
            int highest = 0;
            foreach (TrackGate gate in gates) highest = Mathf.Max(highest, gate.CheckpointIndex);
            return highest;
        }
    }
}
