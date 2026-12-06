using UnityEngine;

namespace RaceBall.Gameplay
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class TrackMover : MonoBehaviour
    {
        [SerializeField] private Vector3 travel;
        [SerializeField] private float swingDegrees;
        [SerializeField] private float spinDegreesPerSecond;
        [SerializeField, Min(.1f)] private float periodSeconds = 4f;

        private Rigidbody body;
        private Vector3 origin;
        private Quaternion orientation;
        private float startTime;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            origin = body.position;
            orientation = body.rotation;
            startTime = Time.fixedTime;
        }

        private void FixedUpdate()
        {
            float time = Time.fixedTime - startTime;
            float wave = Mathf.Sin(time * Mathf.PI * 2f / periodSeconds);
            body.MovePosition(origin + travel * wave);
            body.MoveRotation(orientation * Quaternion.Euler(swingDegrees * wave, spinDegreesPerSecond * time, 0f));
        }
    }
}
