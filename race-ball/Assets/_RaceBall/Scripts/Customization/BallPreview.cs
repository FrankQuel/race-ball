using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace RaceBall.StageTwo
{
    public sealed class BallPreview : MonoBehaviour, IDragHandler
    {
        private int previewLayer = 30;
        private GameObject stage, model;
        private RenderTexture target;
        private Camera previewCamera;
        private RawImage previewImage;
        private float yaw = -25f, pitch = 14f, phase = 1f, lastDrag;

        public void Initialize(int slot = 0)
        {
            previewImage = GetComponent<RawImage>();
            stage = new GameObject("Isolated Ball Preview");
            previewLayer = 30 - Mathf.Clamp(slot,0,3);
            stage.transform.position = new Vector3(slot * 16f, -2000f, 0f);
            target = new RenderTexture(544, 544, 24, RenderTextureFormat.ARGB32) { name = "Ball Preview RT", antiAliasing = 4 };
            target.Create();
            previewImage.texture = target;

            var cameraHost = new GameObject("Ball Preview Camera");
            cameraHost.transform.SetParent(stage.transform, false);
            previewCamera = cameraHost.AddComponent<Camera>();
            previewCamera.transform.localPosition = new Vector3(0, 0, -2.8f);
            previewCamera.orthographic = true;
            previewCamera.orthographicSize = .67f;
            previewCamera.clearFlags = CameraClearFlags.SolidColor;
            previewCamera.backgroundColor = Color.clear;
            previewCamera.nearClipPlane = .1f;
            previewCamera.farClipPlane = 6f;
            previewCamera.cullingMask = 1 << previewLayer;
            previewCamera.allowHDR = false;
            previewCamera.targetTexture = target;
            UniversalAdditionalCameraData options = previewCamera.GetUniversalAdditionalCameraData();
            options.renderPostProcessing = false;
            options.renderShadows = false;
            options.volumeLayerMask = 0;
            SetupLight("Cold key", new Vector3(20, -40, 13), new Color(.79f, .9f, 1f), 1.14f);
            SetupLight("Warm rim", new Vector3(20, 130, -30), new Color(1f, .64f, .36f), .91f);
            SetupLight("Blue fill", new Vector3(-25, 14, 0), new Color(.20f, .52f, 1f), .52f);
        }

        private void SetupLight(string name, Vector3 angle, Color color, float level)
        {
            var host = new GameObject(name);
            host.transform.SetParent(stage.transform, false);
            host.transform.localRotation = Quaternion.Euler(angle);
            Light light = host.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = level;
            light.cullingMask = 1 << previewLayer;
            light.shadows = LightShadows.None;
        }

        public void Show(GameObject visual)
        {
            if (model != null) { model.SetActive(false); Destroy(model); }
            model = Instantiate(visual, stage.transform, false);
            foreach (Transform node in model.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = previewLayer;
            phase = 0;
            model.transform.localScale = Vector3.one * .82f;
        }

        public void OnDrag(PointerEventData eventData)
        {
            lastDrag = Time.unscaledTime;
            yaw -= eventData.delta.x * .54f;
            pitch = Mathf.Clamp(pitch + eventData.delta.y * .42f, -75f, 75f);
        }

        private void LateUpdate()
        {
            if (model == null) return;
            if (Time.unscaledTime - lastDrag > 1f) yaw += 15f * Time.unscaledDeltaTime;
            phase = Mathf.MoveTowards(phase, 1, Time.unscaledDeltaTime * 4.9f);
            model.transform.localRotation = Quaternion.Euler(pitch, yaw, phase * 12f - 12f);
            model.transform.localScale = Vector3.one * Mathf.Lerp(.82f, 1f, Mathf.SmoothStep(0f, 1f, phase));
        }

        private void OnEnable() { if (stage != null) stage.SetActive(true); }
        private void OnDisable() { if (stage != null) stage.SetActive(false); }

        private void OnDestroy()
        {
            if (previewCamera != null) previewCamera.targetTexture = null;
            if (target != null) { target.Release(); Destroy(target); }
            if (stage != null) Destroy(stage);
        }
    }
}
