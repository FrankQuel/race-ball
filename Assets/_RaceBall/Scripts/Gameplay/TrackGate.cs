using UnityEngine;
using RaceBall.StageThree;

namespace RaceBall.Gameplay
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class TrackGate : MonoBehaviour
    {
        [SerializeField] private TrackRace race;
        [SerializeField, Min(0)] private int checkpointIndex;
        [SerializeField] private Transform respawnPoint;

        public int CheckpointIndex => checkpointIndex;
        public Vector3 RespawnPosition => respawnPoint != null ? respawnPoint.position : transform.position;

        private void OnTriggerEnter(Collider other)
        {
            if (race.TryGetComponent(out NetworkTrack online))
            {
                online.Gate(this, other.attachedRigidbody);
                return;
            }
            if (other.attachedRigidbody != race.Player.RB)
                return;
            if (checkpointIndex == 0)
                race.Finish();
            else
                race.ReachCheckpoint(checkpointIndex, respawnPoint.position);
        }
    }
}

