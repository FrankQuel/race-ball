using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace RaceBall.StageTwo
{
    public static class UiKit
    {
        public static readonly Color Cyan = new(.16f, .85f, 1f);
        public static readonly Color Amber = new(1f, .53f, .19f);
        public static readonly Color Ink = new(.035f, .086f, .16f, .96f);
        public static readonly Color Slate = new(.045f, .14f, .24f, .89f);
        public static readonly Color Text = new(.90f, .96f, 1f);
        public static readonly Color Subtle = new(.66f, .79f, .91f);

        public static EventSystem Events()
        {
            if (EventSystem.current != null) return EventSystem.current;
            var host = new GameObject("Race Ball Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
            host.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            return host.GetComponent<EventSystem>();
        }

        public static RectTransform ScreenFrame(string name, int order = 0)
        {
            var root = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var frame = Rect("Design frame", root.transform, 0, 0, 1920, 1080);
            var aspect = frame.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            aspect.aspectRatio = 16f / 9f;
            return frame;
        }

        // Layout coordinates use a centered 1920×1080 design frame, with positive Y up.
        public static RectTransform Rect(string name, Transform parent, float x, float y, float width, float height)
        {
            var result = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            result.SetParent(parent, false);
            result.anchorMin = result.anchorMax = new Vector2(.5f, .5f);
            result.sizeDelta = new Vector2(width, height);
            result.anchoredPosition = new Vector2(x, y);
            return result;
        }

        public static void Fill(RectTransform rect, float margin = 0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.one * margin;
            rect.offsetMax = Vector2.one * -margin;
        }

        public static Image Image(string name, Transform parent, Color color, Sprite sprite = null)
        {
            var image = Rect(name, parent, 0, 0, 0, 0).gameObject.AddComponent<Image>();
            image.color = color;
            image.sprite = sprite;
            image.raycastTarget = false;
            if (sprite != null) image.preserveAspect = true;
            return image;
        }

        public static RawImage Background(Transform parent, Texture texture)
        {
            Image black = Image("Backdrop color", parent, new Color(.012f, .025f, .051f));
            Fill(black.rectTransform);
            var image = Rect("Screen artwork", parent, 0, 0, 0, 0).gameObject.AddComponent<RawImage>();
            Fill(image.rectTransform);
            image.texture = texture;
            image.raycastTarget = false;
            return image;
        }

        public static TextMeshProUGUI Label(string value, Transform parent, float x, float y, float width, float height,
            float size, TextAlignmentOptions align = TextAlignmentOptions.Center, Color? color = null, bool title = false, bool digits = false)
        {
            var label = Rect(value.Length == 0 ? "Label" : value, parent, x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
            var art = RaceCatalog.Current;
            label.font = (digits ? art?.timerFont : title ? art?.titleFont : art?.menuFont) ?? TMP_Settings.defaultFontAsset;
            label.text = value;
            label.fontSize = size;
            label.color = color ?? Text;
            label.alignment = align;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            if (title)
            {
                label.characterSpacing = 3.4f;
                label.enableVertexGradient = true;
                var ice = new Color(.65f, .84f, .98f);
                label.colorGradient = new VertexGradient(Color.white, Color.white, ice, ice);
            }
            return label;
        }

        public static RectTransform Panel(string name, Transform parent, float x, float y, float width, float height)
        {
            var panel = Rect(name, parent, x, y, width, height);
            Image chrome = Image("Beveled metal", panel, Color.white, RaceCatalog.Current.panelChrome);
            chrome.type = UnityEngine.UI.Image.Type.Sliced;
            chrome.preserveAspect = false;
            Fill(chrome.rectTransform);
            var top = Image("Cyan rail", panel, Cyan).rectTransform;
            top.anchorMin = new Vector2(.02f, 1);
            top.anchorMax = new Vector2(.50f, 1);
            top.pivot = new Vector2(.5f, 1);
            top.sizeDelta = new Vector2(0f, 4f);
            var amber = Image("Amber accent", panel, Amber).rectTransform;
            amber.anchorMin = new Vector2(.84f, 0);
            amber.anchorMax = new Vector2(.97f, 0);
            amber.pivot = new Vector2(.5f, 0);
            amber.sizeDelta = new Vector2(0f, 4f);
            return panel;
        }

        public static Button Button(string label, Transform parent, float x, float y, float width, float height, Action action, bool primary = false)
        {
            var root = Rect(label, parent, x, y, width, height);
            var hit = root.gameObject.AddComponent<Image>();
            hit.color = Color.white;
            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = hit;
            button.transition = Selectable.Transition.ColorTint;
            var colors = button.colors;
            colors.normalColor = Slate;
            colors.highlightedColor = new Color(.12f, .44f, .60f);
            colors.selectedColor = new Color(.09f, .35f, .5f);
            colors.pressedColor = new Color(.025f, .19f, .31f);
            colors.disabledColor = new Color(.065f, .075f, .109f, .76f);
            colors.colorMultiplier = 1;
            colors.fadeDuration = .12f;
            button.colors = colors;
            var trim = Image("Highlight", root, primary ? Amber : Cyan).rectTransform;
            trim.anchorMin = new Vector2(0, 0);
            trim.anchorMax = new Vector2(0, 1);
            trim.sizeDelta = new Vector2(3, -8);
            trim.anchoredPosition = new Vector2(2, 0);
            Label(label, root, 0, 0, width - 8, height, Mathf.Min(33, height * .55f));
            button.onClick.AddListener(() => { RaceAudio.Instance?.Click(); action(); });
            return button;
        }

        public static Button Card(string name, Sprite sprite, Transform parent, float x, float y, float width, float height, Action action)
        {
            RectTransform root = Rect(name, parent, x, y, width, height);
            var hit = root.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = hit;
            button.transition = Selectable.Transition.None;
            var spriteImage = Image("Artwork", root, Color.white, sprite);
            Fill(spriteImage.rectTransform);
            root.gameObject.AddComponent<RaceBall.UI.MenuCardFeedback>().SetArtwork(spriteImage);
            button.onClick.AddListener(() => { RaceAudio.Instance?.Click(); action(); });
            return button;
        }

        public static TMP_InputField Field(Transform parent, string value, string placeholder, float x, float y, float width, float height, int limit)
        {
            RectTransform root = Rect(placeholder, parent, x, y, width, height);
            var image = root.gameObject.AddComponent<Image>();
            image.color = new Color(.06f, .15f, .24f);
            TMP_InputField field = root.gameObject.AddComponent<TMP_InputField>();
            var viewport = Rect("Text viewport", root, 0, 0, 0, 0);
            Fill(viewport, 12);
            viewport.gameObject.AddComponent<RectMask2D>();
            var label = Label("", viewport, 0, 0, 0, 0, 32, TextAlignmentOptions.MidlineLeft);
            var hint = Label(placeholder, viewport, 0, 0, 0, 0, 30, TextAlignmentOptions.MidlineLeft, Subtle);
            Fill(label.rectTransform);
            Fill(hint.rectTransform);
            field.targetGraphic = image;
            field.textViewport = viewport;
            field.textComponent = label;
            field.placeholder = hint;
            field.characterLimit = limit;
            field.richText = false;
            field.text = value;
            return field;
        }

        public static void PaintLabel(Button button, string text)
        {
            button.GetComponentInChildren<TMP_Text>().text = text;
        }

        public static IEnumerator Reveal(CanvasGroup group, float duration = .24f)
        {
            group.alpha = 0;
            group.interactable = false;
            for (float t = 0; t < duration; t += Time.unscaledDeltaTime)
            {
                if (group == null || !group.gameObject.activeInHierarchy) yield break;
                group.alpha = Mathf.SmoothStep(0, 1, t / duration);
                yield return null;
            }
            if (group != null && group.gameObject.activeInHierarchy)
            {
                group.alpha = 1;
                group.interactable = true;
            }
        }
    }
}
