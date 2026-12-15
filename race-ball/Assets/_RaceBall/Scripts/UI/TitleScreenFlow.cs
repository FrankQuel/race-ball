using RaceBall.StageTwo;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace RaceBall.UI
{
    public sealed class TitleScreenFlow : MonoBehaviour
    {
        [SerializeField] private CanvasGroup prompt;
        [SerializeField] private CanvasGroup blackout;
        [SerializeField, Min(.1f)] private float pulseSeconds = 1.8f;
        [SerializeField] private string nextScene = "MainMenu";
        private TMP_InputField nameField;
        private TMP_Text message;
        private int openedFrame;

        private void Awake()
        {
            Time.timeScale = 1f;
            blackout.alpha = 0f;
        }

        private void Update()
        {
            if (SceneTransitionManager.Busy) return;
            Keyboard keyboard = Keyboard.current;
            bool enter = keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame);
            if (nameField == null)
            {
                float phase = Time.unscaledTime * 2f * Mathf.PI / pulseSeconds;
                prompt.alpha = Mathf.Lerp(.38f, 1f, .5f + .5f * Mathf.Cos(phase));
                if (enter) ShowProfile();
            }
            else if (enter && openedFrame != Time.frameCount)
            {
                Confirm();
            }
        }

        private void ShowProfile()
        {
            UiKit.Events();
            prompt.alpha = 0;
            openedFrame = Time.frameCount;
            var layer = UiKit.ScreenFrame("Player Profile Overlay", 50);
            var shade = UiKit.Image("Profile Shade", layer.parent, new Color(.008f, .018f, .055f, .73f));
            shade.transform.SetAsFirstSibling();
            UiKit.Fill(shade.rectTransform);
            shade.raycastTarget = true;
            var panel = UiKit.Panel("Player Profile", layer, 0, 5, 750, 404);
            UiKit.Label("PLAYER PROFILE", panel, 0, 116, 675, 85, 61, title: true);
            UiKit.Label("ENTER YOUR NAME", panel, -2, 42, 590, 40, 28, TextAlignmentOptions.MidlineLeft, UiKit.Cyan);
            nameField = UiKit.Field(panel, RaceSave.Data.name, "Player name", 0, -18, 600, 68, 20);
            message = UiKit.Label("", panel, 0, -77, 630, 34, 25, color: UiKit.Amber);
            nameField.onValueChanged.AddListener(_ => message.text = "");
            UiKit.Button("CONTINUE", panel, 0, -140, 305, 65, Confirm, true);
            var group = panel.gameObject.AddComponent<CanvasGroup>();
            StartCoroutine(UiKit.Reveal(group, .32f));
            EventSystem.current.SetSelectedGameObject(nameField.gameObject);
            nameField.ActivateInputField();
        }

        private void Confirm()
        {
            if (nameField == null || SceneTransitionManager.Busy) return;
            if (!RaceSave.SetProfile(nameField.text, RaceSave.Data.description, out string error))
            {
                message.text = error;
                nameField.ActivateInputField();
                return;
            }

            SceneTransitionManager.Navigate(nextScene);
        }
    }
}
