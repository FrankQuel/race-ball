using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace RaceBall.StageTwo
{
    [RequireComponent(typeof(EventSystem))]
    public sealed class MenuFocus : MonoBehaviour
    {
        private Button first;
        private EventSystem events;
        private InputSystemUIInputModule input;

        public static void OnNavigation(Button first)
        {
            EventSystem current = EventSystem.current;
            if (current == null) return;
            if (!current.TryGetComponent(out MenuFocus focus))
                focus = current.gameObject.AddComponent<MenuFocus>();
            focus.first = first;
            current.SetSelectedGameObject(null);
        }

        private void Awake()
        {
            events = GetComponent<EventSystem>();
            input = GetComponent<InputSystemUIInputModule>();
        }

        private void LateUpdate()
        {
            if (events != EventSystem.current || SceneTransitionManager.Busy) return;
            GameObject selected = events.currentSelectedGameObject;
            Mouse mouse = Mouse.current;
            if (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 0f || mouse.leftButton.wasPressedThisFrame)
                && selected != null && selected.TryGetComponent<Button>(out _))
            {
                events.SetSelectedGameObject(null);
                selected = null;
            }

            // Defer the default focus until the user moves through the menu with keyboard or gamepad.
            InputAction move = input?.move?.action;
            if (selected == null && first != null && first.isActiveAndEnabled && first.IsInteractable()
                && move != null && move.WasPerformedThisFrame() && move.ReadValue<Vector2>().sqrMagnitude > .25f)
                events.SetSelectedGameObject(first.gameObject);
        }
    }
}
