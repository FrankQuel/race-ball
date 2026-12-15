using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RaceBall.StageTwo
{
    public sealed class SettingsView
    {
        private readonly MonoBehaviour owner;
        private readonly RectTransform parent;
        private readonly Action close;
        private readonly bool fullBackground;
        private readonly string[] names = { "PLAYER PROFILE", "AUDIO", "GRAPHICS", "CONTROLS" };
        private readonly Button[] tabs = new Button[4];
        private RaceSave.Preferences draft;
        private RectTransform content;
        private TMP_InputField nameInput, descriptionInput;
        private TMP_Text status;
        private string pendingName, pendingDescription;
        private InputActionRebindingExtensions.RebindingOperation rebinding;
        private int category, endedRebinding = -1;
        private static readonly int[] Limits = { 30, 60, 120, 144, -1 };

        public SettingsView(MonoBehaviour owner, RectTransform parent, Action close, bool fullBackground)
        {
            this.owner = owner;
            this.parent = parent;
            this.close = close;
            this.fullBackground = fullBackground;
        }

        public void Build()
        {
            draft = Clone(RaceSave.Data.settings);
            pendingName = RaceSave.Data.name;
            pendingDescription = RaceSave.Data.description;
            if (fullBackground) UiKit.Background(parent, RaceCatalog.Current.settingsBackground);
            UiKit.Label("SETTINGS", parent, 0, 449, 930, 80, 70, title: true);
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                tabs[i] = UiKit.Button(names[i], parent, -604, 222 - 103 * i, 288, 66, () => Show(index));
            }
            status = UiKit.Label("", parent, 168, -392, 1020, 36, 26, color: UiKit.Amber);
            UiKit.Button("BACK", parent, -578, -456, 224, 61, Back);
            UiKit.Button("RESET DEFAULTS", parent, 237, -456, 318, 61, ResetCategory);
            UiKit.Button("APPLY", parent, 559, -456, 244, 61, Apply, true);
            Show(0);
            MenuFocus.OnNavigation(tabs[0]);
        }

        private static RaceSave.Preferences Clone(RaceSave.Preferences source) =>
            JsonUtility.FromJson<RaceSave.Preferences>(JsonUtility.ToJson(source));

        private void KeepProfileDraft()
        {
            if (nameInput == null) return;
            pendingName = nameInput.text;
            pendingDescription = descriptionInput.text;
        }

        private void Show(int index)
        {
            KeepProfileDraft();
            if (rebinding != null) CancelRebind();
            status.text = "";
            if (content != null)
            {
                content.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(content.gameObject);
            }

            nameInput = descriptionInput = null;
            category = index;
            for (int i = 0; i < tabs.Length; i++)
                UiKit.PaintLabel(tabs[i], i == category ? "›  " + names[i] : names[i]);
            content = UiKit.Rect(names[index] + " options", parent, 226, 32, 1110, 650);
            UiKit.Label(names[index], content, -78, 270, 840, 58, 45, TextAlignmentOptions.MidlineLeft, UiKit.Cyan, true);
            switch (index)
            {
                case 0: Profile(); break;
                case 1: Audio(); break;
                case 2: Graphics(); break;
                case 3: Controls(); break;
            }
            owner.StartCoroutine(UiKit.Reveal(content.gameObject.AddComponent<CanvasGroup>(), .17f));
        }

        private void Profile()
        {
            RowLabel("PLAYER NAME", 192);
            nameInput = UiKit.Field(content, pendingName, "Player name", 196, 192, 545, 59, 20);
            RowLabel("PLAYER ID", 104);
            string id = string.IsNullOrEmpty(RaceSave.Data.id) ? "Create your profile to get an ID" : RaceSave.Data.id;
            UiKit.Label(id, content, 120, 104, 420, 54, 20, TextAlignmentOptions.MidlineLeft, digits: true);
            var copy = UiKit.Button("COPY", content, 424, 104, 92, 48, () =>
            {
                GUIUtility.systemCopyBuffer = RaceSave.Data.id;
                status.text = "PLAYER ID COPIED";
            });
            copy.interactable = !string.IsNullOrEmpty(RaceSave.Data.id);
            RowLabel("DESCRIPTION", 16);
            descriptionInput = UiKit.Field(content, pendingDescription, "Short description", 196, 16, 545, 59, 120);
            Stats("EQUIPPED BALL", RaceCatalog.Current.skins[RaceSave.Data.equipped].title, -76);
            Stats("BALLS UNLOCKED", RaceSave.UnlockedCount + " / 9", -137);
            Stats("TRACKS COMPLETED", RaceSave.CompletedCount + " / 4", -198);
            Stats("RACES FINISHED", RaceSave.Data.races.ToString(), -259);
        }

        private void Stats(string label, string value, float y)
        {
            RowLabel(label, y);
            UiKit.Label(value, content, 196, y, 545, 48, 31, TextAlignmentOptions.MidlineLeft);
        }

        private void Audio()
        {
            Volume("MASTER VOLUME", 183, draft.master, x => draft.master = x);
            Volume("MUSIC VOLUME", 84, draft.music, x => draft.music = x);
            Volume("SOUND EFFECTS VOLUME", -15, draft.effects, x => draft.effects = x);
            Volume("UI VOLUME", -114, draft.ui, x => draft.ui = x);
            MakeToggle("MUTE ALL", -214, draft.mute, x => { draft.mute = x; RaceAudio.Instance?.Apply(draft); });
        }

        private void Volume(string label, float y, float value, Action<float> set)
        {
            RowLabel(label, y);
            var holder = UiKit.Rect(label + " slider", content, 137, y, 400, 55);
            var range = holder.gameObject.AddComponent<Slider>();
            var baseImage = UiKit.Image("Track", holder, UiKit.Ink);
            baseImage.rectTransform.sizeDelta = new Vector2(400, 10);
            var fillArea = UiKit.Rect("Fill area", holder, 0, 0, 400, 10);
            var fill = UiKit.Image("Filled value", fillArea, UiKit.Cyan);
            UiKit.Fill(fill.rectTransform);
            var handleArea = UiKit.Rect("Handle area", holder, 0, 0, 400, 55);
            var handle = UiKit.Image("Handle", handleArea, UiKit.Text);
            handle.rectTransform.sizeDelta = new Vector2(20, 38);
            handle.raycastTarget = true;
            baseImage.raycastTarget = true;
            range.fillRect = fill.rectTransform;
            range.handleRect = handle.rectTransform;
            range.targetGraphic = handle;
            range.SetValueWithoutNotify(value);
            TMP_Text percent = UiKit.Label(Mathf.RoundToInt(value * 100) + "%", content, 402, y, 115, 54, 28, digits: true);
            range.onValueChanged.AddListener(x =>
            {
                set(x);
                percent.text = Mathf.RoundToInt(x * 100) + "%";
                RaceAudio.Instance?.Apply(draft);
            });
        }

        private void Graphics()
        {
            var choices = Screen.resolutions.Select(x => new Vector2Int(x.width, x.height)).Distinct().ToList();
            var resolution = new Vector2Int(draft.width > 0 ? draft.width : Screen.width, draft.height > 0 ? draft.height : Screen.height);
            if (!choices.Contains(resolution)) choices.Add(resolution);
            Drop("RESOLUTION", 202, choices.Select(x => $"{x.x} × {x.y}").ToArray(), choices.IndexOf(resolution),
                index => { draft.width = choices[index].x; draft.height = choices[index].y; });
            int mode = draft.displayMode >= 0 ? draft.displayMode : Array.IndexOf(RaceGraphics.Modes, Screen.fullScreenMode);
            Drop("DISPLAY MODE", 146, new[] { "WINDOWED", "BORDERLESS", "FULLSCREEN" }, Mathf.Max(0, mode), index => draft.displayMode = index);
            Drop("GRAPHICS QUALITY", 90, QualitySettings.names, draft.quality >= 0 ? draft.quality : QualitySettings.GetQualityLevel(), index => draft.quality = index);
            MakeToggle("VERTICAL SYNC", 34, draft.sync > 0, x => draft.sync = x ? 1 : 0);
            Drop("FRAME RATE LIMIT", -22, new[] { "30 FPS", "60 FPS", "120 FPS", "144 FPS", "UNLIMITED" },
                Mathf.Max(0, Array.IndexOf(Limits, draft.frameRate)), index => draft.frameRate = Limits[index]);
            Drop("SHADOW QUALITY", -78, new[] { "OFF", "NEAR", "FAR" }, draft.shadows, index => draft.shadows = index);
            MakeToggle("BLOOM", -134, draft.bloom, x => draft.bloom = x);
            MakeToggle("MOTION BLUR", -190, draft.motionBlur, x => draft.motionBlur = x);
            Drop("ANTI-ALIASING", -246, new[] { "OFF", "FXAA", "SMAA" }, draft.antialiasing, index => draft.antialiasing = index);
        }

        private void RowLabel(string text, float y) =>
            UiKit.Label(text, content, -309, y, 385, 52, 30, TextAlignmentOptions.MidlineLeft);

        private void MakeToggle(string label, float y, bool value, Action<bool> set)
        {
            RowLabel(label, y);
            Image plate = UiKit.Image(label + " toggle", content, UiKit.Slate);
            plate.rectTransform.anchoredPosition = new Vector2(-4, y);
            plate.rectTransform.sizeDelta = new Vector2(135, 47);
            plate.raycastTarget = true;
            var toggle = plate.gameObject.AddComponent<Toggle>();
            var marker = UiKit.Image("Toggle lit", plate.transform, new Color(.055f, .37f, .48f));
            UiKit.Fill(marker.rectTransform, 3);
            var state = UiKit.Label(value ? "ON" : "OFF", plate.transform, 0, 0, 130, 45, 25);
            toggle.targetGraphic = plate;
            toggle.graphic = marker;
            toggle.isOn = value;
            toggle.onValueChanged.AddListener(on => { state.text = on ? "ON" : "OFF"; RaceAudio.Instance?.Click(); set(on); });
        }

        private void Drop(string label, float y, string[] values, int selected, Action<int> apply)
        {
            RowLabel(label, y);
            Image plate = UiKit.Image(label + " dropdown", content, UiKit.Slate);
            plate.rectTransform.anchoredPosition = new Vector2(160, y);
            plate.rectTransform.sizeDelta = new Vector2(450, 47);
            plate.raycastTarget = true;
            var dropdown = plate.gameObject.AddComponent<TMP_Dropdown>();
            dropdown.targetGraphic = plate;
            dropdown.captionText = UiKit.Label("", plate.transform, -12, 0, 411, 42, 27, TextAlignmentOptions.MidlineLeft);
            UiKit.Label("⌄", plate.transform, 199, 2, 34, 42, 27, color: UiKit.Cyan);
            var list = UiKit.Image("Dropdown list", plate.transform, UiKit.Ink);
            list.rectTransform.anchorMin = new Vector2(0, 0);
            list.rectTransform.anchorMax = new Vector2(1, 0);
            list.rectTransform.pivot = new Vector2(.5f, 1);
            list.rectTransform.sizeDelta = new Vector2(0, Mathf.Min(values.Length, 7) * 43f);
            list.rectTransform.anchoredPosition = Vector2.zero;
            list.raycastTarget = true;
            var wheel = list.gameObject.AddComponent<ScrollRect>();
            wheel.horizontal = false;
            var viewport = UiKit.Rect("Options viewport", list.transform, 0, 0, 0, 0);
            UiKit.Fill(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            wheel.viewport = viewport;
            var rows = UiKit.Rect("Options", viewport, 0, 0, 0, 43);
            rows.anchorMin = new Vector2(0, 1);
            rows.anchorMax = new Vector2(1, 1);
            rows.pivot = new Vector2(.5f, 1);
            rows.anchoredPosition = Vector2.zero;
            wheel.content = rows;
            Image item = UiKit.Image("Option", rows, UiKit.Slate);
            item.rectTransform.anchorMin = new Vector2(0, 0);
            item.rectTransform.anchorMax = new Vector2(1, 0);
            item.rectTransform.sizeDelta = new Vector2(0, 43);
            item.rectTransform.anchoredPosition = new Vector2(0, 21.5f);
            item.raycastTarget = true;
            var check = UiKit.Image("Selected option", item.transform, new Color(.055f,.42f,.53f));
            UiKit.Fill(check.rectTransform, 2);
            var option = item.gameObject.AddComponent<Toggle>();
            option.targetGraphic = item;
            option.graphic = check;
            dropdown.template = list.rectTransform;
            dropdown.itemText = UiKit.Label("", item.transform, -8, 0, 407, 40, 27, TextAlignmentOptions.MidlineLeft);
            list.gameObject.SetActive(false);
            dropdown.ClearOptions();
            dropdown.AddOptions(values.ToList());
            dropdown.SetValueWithoutNotify(Mathf.Clamp(selected, 0, values.Length - 1));
            dropdown.RefreshShownValue();
            dropdown.onValueChanged.AddListener(index => { RaceAudio.Instance?.Click(); apply(index); });
        }

        private void Controls()
        {
            for (int i = 0; i < RaceInputs.Labels.Length; i++)
            {
                int index = i;
                float y = 196 - i * 68;
                RowLabel(RaceInputs.Labels[i], y);
                Button control = null;
                control = UiKit.Button(RaceInputs.Display(draft.keys, i), content, 123, y, 400, 48, () => Bind(index, control));
            }
            UiKit.Label("Arrow keys remain available. Escape always pauses.", content, 0, -280, 970, 43, 24, color: UiKit.Subtle);
        }

        private void Bind(int index, Button button)
        {
            CancelRebind();
            status.text = "PRESS A KEY  •  ESC CANCELS";
            UiKit.PaintLabel(button, "PRESS A KEY");
            rebinding = RaceInputs.Rebind(index, draft.keys, newPath =>
            {
                rebinding = null;
                endedRebinding = Time.frameCount;
                if (newPath == null) status.text = "BINDING CANCELED";
                else if (RaceInputs.Conflicts(index, newPath, draft.keys)) status.text = "THAT KEY IS ALREADY IN USE";
                else { draft.keys[index] = newPath; status.text = "BINDING READY TO APPLY"; }
                if (button != null) UiKit.PaintLabel(button, RaceInputs.Display(draft.keys, index));
            });
        }

        private void CancelRebind() => rebinding?.Cancel();

        public bool ConsumeEscape()
        {
            if (rebinding == null) return endedRebinding == Time.frameCount;
            CancelRebind();
            return true;
        }

        public void Discard()
        {
            CancelRebind();
            RaceAudio.Instance?.Apply(RaceSave.Data.settings);
        }

        private void Back() { Discard(); close(); }

        private void Apply()
        {
            KeepProfileDraft();
            if (category == 0 || pendingName != RaceSave.Data.name || pendingDescription != RaceSave.Data.description)
            {
                if (!RaceSave.SetProfile(pendingName, pendingDescription, out string error)) { status.text = error; return; }
                pendingName = RaceSave.Data.name;
            }
            RaceSave.Data.settings = Clone(draft);
            RaceGraphics.Apply(draft, true);
            RaceAudio.Instance?.Apply(draft);
            RaceInputs.Apply(draft.keys);
            RaceSave.Save();
            if (category == 0) Show(category);
            status.text = "CHANGES APPLIED";
        }

        private void ResetCategory()
        {
            var defaults = new RaceSave.Preferences();
            switch (category)
            {
                case 0:
                    if (descriptionInput != null) descriptionInput.text = "";
                    break;
                case 1:
                    draft.master = defaults.master; draft.music = defaults.music;
                    draft.effects = defaults.effects; draft.ui = defaults.ui; draft.mute = defaults.mute;
                    RaceAudio.Instance?.Apply(draft);
                    break;
                case 2:
                    var current = Screen.currentResolution;
                    draft.width = current.width; draft.height = current.height;
                    draft.displayMode = 1; draft.quality = Mathf.Max(0, QualitySettings.names.Length - 1);
                    draft.sync = defaults.sync; draft.frameRate = defaults.frameRate;
                    draft.shadows = defaults.shadows; draft.bloom = defaults.bloom; draft.motionBlur = defaults.motionBlur;
                    draft.antialiasing = defaults.antialiasing;
                    break;
                case 3:
                    draft.keys = defaults.keys;
                    break;
            }
            Show(category);
            status.text = "DEFAULTS READY TO APPLY";
        }
    }
}
