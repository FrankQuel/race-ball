using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RaceBall.StageTwo
{
    public sealed class SceneTransitionManager : MonoBehaviour
    {
        private static SceneTransitionManager instance;
        private CanvasGroup veil;
        private RectTransform sweep;
        public static bool Busy => instance != null && instance.busy;
        private bool busy;

        public static bool Navigate(string scene)
        {
            if (Busy || !Application.CanStreamedLevelBeLoaded(scene)) return false;
            if (instance == null)
            {
                instance = new GameObject("Scene Transition").AddComponent<SceneTransitionManager>();
                DontDestroyOnLoad(instance.gameObject);
            }
            instance.busy = true;
            instance.StartCoroutine(instance.Change(scene));
            return true;
        }

        private void Awake()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            gameObject.AddComponent<GraphicRaycaster>();
            veil = gameObject.AddComponent<CanvasGroup>();
            veil.alpha = 0;
            veil.blocksRaycasts = false;
            UiKit.Fill(UiKit.Image("Navy veil", transform, new Color(.012f, .033f, .081f)).rectTransform);
            RectTransform line = UiKit.Image("Energy sweep", transform, UiKit.Cyan).rectTransform;
            line.anchorMin = new Vector2(0, 0);
            line.anchorMax = new Vector2(0, 1);
            line.sizeDelta = new Vector2(6, 0);
            sweep = line;
            var accent = UiKit.Image("Orange accent", line, UiKit.Amber).rectTransform;
            accent.anchorMin = new Vector2(0, .215f);
            accent.anchorMax = new Vector2(1, .237f);
            accent.offsetMin = new Vector2(-5, 0);
            accent.offsetMax = new Vector2(4, 0);
        }

        private IEnumerator Change(string scene)
        {
            veil.blocksRaycasts = true;
            yield return Animate(0f, 1f, .32f, false);
            AsyncOperation load = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            if (load != null) yield return load;
            yield return Animate(1f, 0f, .31f, true);
            veil.blocksRaycasts = false;
            busy = false;
        }

        private IEnumerator Animate(float start, float end, float duration, bool reverse)
        {
            for (float t = 0; t < duration; t += Time.unscaledDeltaTime)
            {
                float fraction = Mathf.SmoothStep(0f, 1f, t / duration);
                veil.alpha = Mathf.Lerp(start, end, fraction);
                float x = reverse ? 1f - fraction : fraction;
                sweep.anchorMin = new Vector2(x, 0);
                sweep.anchorMax = new Vector2(x, 1);
                yield return null;
            }
            veil.alpha = end;
        }
    }
}
