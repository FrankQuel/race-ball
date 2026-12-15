using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RaceBall.UI
{
    public sealed class MenuCardFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler, ISubmitHandler
    {
        [SerializeField] private Image artwork;
        [SerializeField, Min(1f)] private float hoverScale = 1.045f;
        [SerializeField, Range(.85f, 1f)] private float pressedScale = .97f;
        [SerializeField, Min(1f)] private float response = 18f;
        private bool hovered;
        private bool selected;
        private bool pressed;
        private float submitUntil;

        public void SetArtwork(Image image) => artwork = image;

        private void Update()
        {
            bool highlight = hovered || selected;
            bool depress = pressed || Time.unscaledTime < submitUntil;
            float target = depress ? pressedScale : highlight ? hoverScale : 1f;
            float delta = 1f - Mathf.Exp(-response * Time.unscaledDeltaTime);
            artwork.rectTransform.localScale = Vector3.Lerp(artwork.rectTransform.localScale, Vector3.one * target, delta);
            Color tint = depress ? new Color(.83f, .87f, .94f) : highlight ? Color.white : new Color(.9f, .93f, .97f);
            artwork.color = Color.Lerp(artwork.color, tint, delta);
        }

        public void OnPointerEnter(PointerEventData eventData) => hovered = true;
        public void OnPointerExit(PointerEventData eventData) { hovered = false; pressed = false; }
        public void OnPointerDown(PointerEventData eventData) { if (eventData.button == PointerEventData.InputButton.Left) pressed = true; }
        public void OnPointerUp(PointerEventData eventData) => pressed = false;
        public void OnSelect(BaseEventData eventData) => selected = !(eventData is PointerEventData);
        public void OnDeselect(BaseEventData eventData) => selected = false;
        public void OnSubmit(BaseEventData eventData) => submitUntil = Time.unscaledTime + .12f;
    }
}


