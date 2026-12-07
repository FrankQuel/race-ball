using RaceBall.StageTwo;
using RaceBall.StageThree;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace RaceBall.Gameplay
{
    public sealed class TrackRace : MonoBehaviour
    {
        [SerializeField] private MarbleController player;
        [SerializeField] private CinemachineVirtualCameraBase followCamera;
        [SerializeField] private TMP_Text clock;
        [SerializeField] private TMP_Text notice;
        [SerializeField] private float fallHeight;
        [SerializeField, Min(0)] private int countdown = 3;

        private TrackRoute route;
        private bool multiplayer;
        private Vector3 respawnPosition;
        private Quaternion startRotation;
        private int checkpointIndex;
        private bool started, finished, paused, counting;
        private double startTime, checkpointNoticeUntil;
        private string raceId;
        private int finalTime, currentNumber;
        private float countdownElapsed, goElapsed;
        private RacePresentation panel;

        public MarbleController Player => player;
        public CinemachineVirtualCameraBase FollowCamera => followCamera;
        public float FallHeight => fallHeight;
        public bool Running => started && !finished && !paused;
        public bool Finished => finished;
        public bool Paused => paused;
        public int TrackIndex { get; private set; }
        public int Checkpoint => checkpointIndex;
        public int Elapsed => finished ? finalTime : started ? Mathf.Max(0, (int)((Time.timeAsDouble - startTime) * 1000d)) : 0;

        private void Start()
        {
            TrackIndex = RaceCatalog.Current.TrackIndex(gameObject.scene.name);
            multiplayer = NetworkTrack.Attach(this);
            if (multiplayer) return;
            route = FindAnyObjectByType<TrackRoute>();
            respawnPosition = player.RB.position;
            startRotation = player.RB.rotation;
            HideOriginalHud();
            BallSkin.Apply(player.transform);
            player.ClearInput();
            player.enabled = false;
            player.RB.isKinematic = true;
            Time.timeScale = 0;
            SetCursor(true);
            panel = new RacePresentation(this);
            panel.Build();
        }

        public void HideOriginalHud()
        {
            if (clock != null)
            {
                Canvas oldHud = clock.GetComponentInParent<Canvas>();
                if (oldHud != null) oldHud.gameObject.SetActive(false);
            }
            if (notice != null) notice.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (multiplayer || panel == null || SceneTransitionManager.Busy) return;
            if (RaceInputs.Pressed(RaceInputs.Command.Pause) && !finished)
            {
                if (paused) panel.Escape();
                else Pause();
                return;
            }

            if (!paused && (RaceInputs.Pressed(RaceInputs.Command.Restart)
                || (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame)))
            {
                Restart();
                return;
            }

            if (paused || finished) return;
            if (!started)
            {
                TickCountdown();
                return;
            }

            panel.SetTime(Elapsed);
            if (checkpointNoticeUntil > 0d && Time.timeAsDouble >= checkpointNoticeUntil)
            {
                checkpointNoticeUntil = 0d;
                panel.SetCheckpoint(checkpointIndex);
            }
            if (goElapsed < .66f)
            {
                goElapsed += Time.unscaledDeltaTime;
                panel.Countdown(0, goElapsed / .66f);
            }
            if (player.RB.position.y < fallHeight) Respawn(respawnPosition);
        }

        private void TickCountdown()
        {
            if (!counting)
            {
                counting = true;
                currentNumber = countdown;
                if (currentNumber <= 0) { StartDriving(); return; }
                RaceAudio.Instance?.Countdown(false);
                panel.Countdown(currentNumber, 0);
                return;
            }

            countdownElapsed += Time.unscaledDeltaTime;
            if (countdownElapsed >= 1f)
            {
                countdownElapsed -= 1f;
                currentNumber--;
                if (currentNumber <= 0) { StartDriving(); return; }
                RaceAudio.Instance?.Countdown(false);
            }
            panel.Countdown(currentNumber, countdownElapsed);
        }

        private void StartDriving()
        {
            started = true;
            raceId = System.Guid.NewGuid().ToString("N");
            startTime = Time.timeAsDouble;
            player.RB.isKinematic = false;
            player.enabled = true;
            Time.timeScale = 1f;
            panel.Countdown(0, 0);
            RaceAudio.Instance?.Countdown(true);
            RaceAudio.Instance?.StartRace(TrackIndex);
        }

        public void ReachCheckpoint(int index, Vector3 spawn)
        {
            if (!Running || SceneTransitionManager.Busy || index != checkpointIndex + 1) return;
            checkpointIndex = index;
            respawnPosition = spawn;
            panel.SetCheckpoint(index);
        }

        public void Finish()
        {
            if (!Running || SceneTransitionManager.Busy) return;
            if (route != null && checkpointIndex != route.required)
            {
                checkpointNoticeUntil = Time.timeAsDouble + 4d;
                panel.ShowMissingCheckpoint(checkpointIndex + 1);
                return;
            }
            finalTime = Mathf.Max(1, Elapsed);
            finished = true;
            player.enabled = false;
            Time.timeScale = 0f;
            SetCursor(false);
            RaceSave.Result result = RaceSave.CompleteTrack(TrackIndex, finalTime, raceId);
            RaceAudio.Instance?.Finish();
            RaceAudio.Instance?.Results();
            panel.ShowResults(finalTime, result);
        }

        private void Pause()
        {
            paused = true;
            player.enabled = false;
            Time.timeScale = 0f;
            SetCursor(false);
            panel.SetTime(Elapsed);
            panel.ShowPause();
            RaceAudio.Instance?.Pause(true);
        }

        public void Resume()
        {
            if (!paused || SceneTransitionManager.Busy) return;
            paused = false;
            player.ClearInput();
            player.enabled = started;
            Time.timeScale = started ? 1f : 0f;
            SetCursor(true);
            panel.HideOverlay(true);
            RaceAudio.Instance?.Pause(false);
            panel.RefreshDriver();
        }

        public void Restart()
        {
            if (!SceneTransitionManager.Navigate(SceneManager.GetActiveScene().name)) return;
            RaceAudio.Instance?.CountdownSilence();
            player.enabled = false;
            Time.timeScale = 0f;
        }

        private void Respawn(Vector3 position)
        {
            Rigidbody body = player.RB;
            Vector3 delta = position - body.position;
            body.position = position;
            body.rotation = startRotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            player.ClearInput();
            followCamera.OnTargetObjectWarped(player.transform, delta);
        }

        private static void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void OnDestroy()
        {
            if (started && !finished && !multiplayer) RaceSave.RecordAbandoned(raceId, TrackIndex, Elapsed);
            Time.timeScale = 1f;
            SetCursor(false);
            panel?.Dispose();
        }
    }
}
