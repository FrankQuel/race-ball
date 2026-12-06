using UnityEngine;

namespace RaceBall.StageThree
{
    public sealed class TrackRoute : MonoBehaviour
    {
        public int required;
        public Vector3[] waypoints;
        public Vector3[] checkpoints;
        public Vector3 startForward = Vector3.forward;
        [SerializeField] private Transform startGrid;
        private int[] station;
        private float[] arcLength;

        private void Awake()
        {
            if (waypoints == null || waypoints.Length < 2 || checkpoints == null) return;
            arcLength = new float[waypoints.Length];
            station = new int[checkpoints.Length];
            for (int i = 1; i < arcLength.Length; i++) arcLength[i] = arcLength[i - 1] + Vector3.Distance(waypoints[i - 1], waypoints[i]);
            for (int i = 1; i < station.Length; i++)
            {
                int closest = station[i-1];
                for (int j = closest + 1; j < waypoints.Length; j++)
                    if ((waypoints[j]-checkpoints[i]).sqrMagnitude < (waypoints[closest]-checkpoints[i]).sqrMagnitude) closest = j;
                station[i] = closest;
            }
        }

        public float NextSegment(int progress, Vector3 position)
        {
            if (station == null || progress < 0 || progress+1 >= station.Length) return 0;
            int from = station[progress], to = station[progress+1];
            float distance = float.PositiveInfinity, travelled = 0;
            for (int i = from; i < to; i++)
            {
                Vector3 direction = waypoints[i+1]-waypoints[i];
                float t = Mathf.Clamp01(Vector3.Dot(position-waypoints[i],direction)/Mathf.Max(.01f,direction.sqrMagnitude));
                float closest = (position-waypoints[i]-direction*t).sqrMagnitude;
                if (closest >= distance) continue;
                distance = closest;
                travelled = Mathf.Lerp(arcLength[i],arcLength[i+1],t)-arcLength[from];
            }
            return Mathf.Clamp01(travelled/Mathf.Max(.01f,arcLength[to]-arcLength[from]));
        }

        public Vector3 Spawn(Vector3 origin, int slot, int count)
        {
            Vector3 side = Vector3.Cross(Vector3.up, startForward).normalized;
            return origin + side * ((slot - (count - 1) * .5f) * 1.65f);
        }

        internal void ConfigureStartingGrid(int drivers)
        {
            if (startGrid == null) return;
            Vector3 scale = startGrid.localScale;
            scale.x = 1f + (drivers - 1) * .10f;
            startGrid.localScale = scale;
        }
    }
}
