using UnityEngine;

namespace RaceBall.Gameplay
{
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class TrackMover : MonoBehaviour
    {
        [SerializeField] private Vector3 travel;
        [SerializeField] private float swingDegrees;
        [SerializeField] private float spinDegreesPerSecond;
        [SerializeField, Min(.1f)] private float periodSeconds = 4f;

        [SerializeField] private bool shuttle;
        [SerializeField, Min(.1f)] private float dwellSeconds = 2.5f;
        [SerializeField, Min(0f)] private float phaseSeconds;

        private Rigidbody body;
        private Vector3 origin;
        private Quaternion orientation;
        private float startTime;
        internal Vector3 SurfaceVelocity { get; private set; }
        internal bool IsShuttle => shuttle;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            origin = body.position;
            orientation = body.rotation;
            startTime = Time.fixedTime;
        }

        public void ConfigureShuttle(Vector3 destination, float crossing, float dwell, float phase = 0)
        {
            shuttle = true;
            travel = destination - transform.position;
            periodSeconds = crossing;
            dwellSeconds = dwell;
            phaseSeconds = phase;
        }

        private void OnEnable()
        {
            if (shuttle) startTime = Time.fixedTime;
            SurfaceVelocity = Vector3.zero;
        }

        private void FixedUpdate()
        {
            float time = Time.fixedTime - startTime;
            if (shuttle)
            {
                float leg = periodSeconds + dwellSeconds;
                float cycle = Mathf.Repeat(time + phaseSeconds, 2f * leg);
                float travelTime = Mathf.Repeat(cycle, leg) - dwellSeconds;
                float fraction = Mathf.SmoothStep(0, 1, Mathf.Clamp01(travelTime / periodSeconds));
                Vector3 next = origin + travel * (cycle < leg ? fraction : 1f - fraction);
                SurfaceVelocity = (next - body.position) / Time.fixedDeltaTime;
                body.MovePosition(next);
                return;
            }
            float wave = Mathf.Sin(time * Mathf.PI * 2f / periodSeconds);
            body.MovePosition(origin + travel * wave);
            body.MoveRotation(orientation * Quaternion.Euler(swingDegrees * wave, spinDegreesPerSecond * time, 0f));
        }
    }
}
