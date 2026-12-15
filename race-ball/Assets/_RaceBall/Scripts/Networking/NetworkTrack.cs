using System;
using System.Collections.Generic;
using System.Linq;
using RaceBall.Gameplay;
using RaceBall.StageTwo;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RaceBall.StageThree
{
    public sealed class NetworkTrack : MonoBehaviour
    {
        internal sealed class Vehicle
        {
            public RaceMember driver;
            public MarbleController controller;
            public Vector3 spawn, spawnForward;
            public RigidbodyInterpolation raceInterpolation;
            public int waypoint, safeWaypoint, lastRespawn;
            public double botJump;
            public bool waitingForSpace, receivedPose;
        }

        private readonly List<Vehicle> vehicles = new();
        private TrackRoute route;
        private OnlineGame session;
        private TrackRace single;
        private TrackMover[] movers;
        private TransformSample[] obstacleTargets;
        private CinemachineVirtualCameraBase cameraRig;
        private CinemachineCamera startingCamera;
        private NetworkHud hud;
        private Vehicle local, spectated;
        private string raceId;
        internal RaceMember Spectated => spectated?.driver;
        private int heat;
        private bool live, startedVisuals;
        private readonly RaycastHit[] spawnSurfaces = new RaycastHit[12];

        internal static bool Attach(TrackRace race)
        {
            OnlineGame manager = OnlineGame.Existing;
            if (manager == null || manager.Room == null || manager.Room.phase is SessionPhase.Lobby or SessionPhase.Closed
                || RaceCatalog.Current.tracks[manager.Room.track].scene != race.gameObject.scene.name) return false;
            var network = race.gameObject.AddComponent<NetworkTrack>();
            network.Initialize(race, manager);
            return true;
        }

        private void Initialize(TrackRace race, OnlineGame manager)
        {
            session = manager;
            raceId = manager.Room.RaceId;
            single = race;
            heat = session.Room.heat;
            route = FindAnyObjectByType<TrackRoute>();
            Time.timeScale = 1f;
            race.HideOriginalHud();
            cameraRig = race.FollowCamera;
            var player = race.Player;
            Vector3 origin = player.RB.position;
            int count = session.Room.players.Length;

            // Keep the serialized player in slot zero; the other slots reuse the identical physical prefab hierarchy.
            var controllers = new MarbleController[count];
            controllers[0] = player;
            for (int i = 1; i < count; i++) controllers[i] = Instantiate(player, null);
            for (int i = 0; i < count; i++)
            {
                RaceMember racer = session.Room.players[i];
                MarbleController controller = controllers[i];
                controller.gameObject.name = "Race Ball · " + racer.name;
                controller.enabled = false;
                int gridSlot = (racer.slot + heat) % count;
                Vector3 spawn = route != null ? route.Spawn(origin, gridSlot, count)
                    : origin + Vector3.right * ((gridSlot - (count - 1) * .5f) * 1.65f);
                Rigidbody body = controller.RB;
                RigidbodyInterpolation raceInterpolation = body.interpolation;
                body.isKinematic = true;
                body.interpolation = RigidbodyInterpolation.None;
                // Set the render pose immediately, before the first physics step or network snapshot.
                controller.transform.position = spawn;
                body.position = spawn;
                if (!session.IsAuthority) foreach (Collider collider in controller.GetComponentsInChildren<Collider>()) collider.enabled = false;
                BallSkin.ApplyVisual(controller.transform, racer.skin);
                vehicles.Add(new Vehicle { driver = racer, controller = controller, spawn = spawn,
                    spawnForward = route != null ? route.startForward : Vector3.forward,
                    raceInterpolation = raceInterpolation, waypoint = 1, safeWaypoint = 1 });
                if (session.IsAuthority)
                {
                    racer.position = spawn;
                    racer.rotation = controller.transform.rotation;
                }
            }
            movers = FindObjectsByType<TrackMover>().OrderBy(x => StableKey(x.transform), StringComparer.Ordinal).ToArray();
            foreach (var mover in movers) mover.enabled = false;
            local = vehicles.Find(v => v.driver.id == session.LocalId);
            if (RaceEnvironment.Dedicated)
            {
                foreach (Camera camera in FindObjectsByType<Camera>()) camera.enabled = false;
                foreach (AudioListener listener in FindObjectsByType<AudioListener>()) listener.enabled = false;
            }
            else if (local != null)
            {
                cameraRig.Follow = cameraRig.LookAt = local.controller.transform;
                FrameStartingGrid(origin, count);
                hud = new NetworkHud(this, session);
                hud.Build(vehicles);
                SetCursor(true);
            }
            session.TrackReady(this);
        }

        private void FrameStartingGrid(Vector3 origin, int count)
        {
            Vector3 heading = route != null ? route.startForward : Vector3.forward;
            float distance = count == 3 ? 9f : 7.5f;
            Vector3 position = origin - heading * distance + Vector3.up * 4.2f;
            Vector3 aim = origin + heading * 1.5f + Vector3.up * .7f;
            var gridView = new GameObject("Starting grid camera");
            gridView.transform.SetParent(transform);
            gridView.transform.SetPositionAndRotation(position, Quaternion.LookRotation(aim - position));
            startingCamera = gridView.AddComponent<CinemachineCamera>();
            startingCamera.Priority = cameraRig.Priority.Value + 1;
            startingCamera.Lens.FieldOfView = 45f;
        }

        private static string StableKey(Transform node)
        {
            string key = "";
            for (Transform current = node; current != null; current = current.parent)
                key = current.GetSiblingIndex().ToString("D5") + "/" + key;
            return key;
        }

        private void Update()
        {
            RaceRoom room = session.Room;
            if (room == null || raceId != room.RaceId) return;
            live = !session.Pending && room.phase == SessionPhase.Racing && session.ServerClock >= room.startsAt;
            if (live && !startedVisuals)
            {
                startedVisuals = true;
                RaceAudio.Instance?.StartRace(room.track);
                if (startingCamera != null) startingCamera.enabled = false;
                if (session.IsAuthority)
                {
                    foreach (Vehicle car in vehicles)
                    {
                        Rigidbody body = car.controller.RB;
                        body.isKinematic = car.driver.times[heat] != -2;
                        body.detectCollisions = !body.isKinematic;
                        if (!body.isKinematic) body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                        body.interpolation = car.raceInterpolation;
                    }
                    foreach (TrackMover mover in movers) mover.enabled = true;
                }
            }
            var driver = session.LocalPlayer;
            if (local != null && (room.phase == SessionPhase.Racing || room.phase == SessionPhase.Results)
                && driver != null && driver.times[heat] != -2) FollowActiveDriver(room);
            if (local != null && !RaceEnvironment.Dedicated && live && driver?.times[heat] == -2 && driver.connected)
            {
                if (session.Autopilot)
                {
                    SteerAutopilot(driver, out Vector2 steering, out bool hop);
                    session.SendDrive(steering, hop);
                    if (OnlineGame.Now >= autopilotReport)
                    {
                        autopilotReport = OnlineGame.Now + 10;
                        Debug.Log($"RACE BALL AUTOPILOT POSE heat {heat + 1} checkpoint {driver.checkpoint}/{(route != null ? route.required : 0)} " +
                            $"segment {driver.segment:F1} position {driver.position} motion frames {session.MotionFrames}");
                    }
                }
                else
                {
                    Vector2 control = MarbleController.ReadDrive();
                    Transform view = Camera.main?.transform;
                    var forward = Quaternion.Euler(0, view != null ? view.eulerAngles.y : 0, 0)
                        * new Vector3(control.x, 0, control.y);
                    session.SendDrive(new Vector2(forward.x, forward.z), MarbleController.ReadJump());
                }
            }
            hud?.Update(vehicles);
        }

        private void FollowActiveDriver(RaceRoom room)
        {
            if (cameraRig == null) return;
            Keyboard keyboard = Keyboard.current;
            int change = keyboard?.eKey.wasPressedThisFrame == true ? 1 : keyboard?.qKey.wasPressedThisFrame == true ? -1 : 0;
            bool Active(Vehicle v)
            {
                if (v == null) return false;
                foreach (var player in room.players)
                    if (player.id == v.driver.id) return player.connected && player.times[heat] == -2;
                return false;
            }
            if (change == 0 && Active(spectated)) return;
            int index = spectated != null ? vehicles.IndexOf(spectated) : change < 0 ? 0 : -1;
            spectated = null;
            int direction = change < 0 ? -1 : 1;
            for (int i = 1; i <= vehicles.Count; i++)
            {
                Vehicle candidate = vehicles[(index + vehicles.Count + i * direction) % vehicles.Count];
                if (!Active(candidate)) continue;
                spectated = candidate;
                break;
            }
            Transform target = (spectated ?? local).controller.transform;
            if (cameraRig.Follow != target) cameraRig.Follow = cameraRig.LookAt = target;
        }

        private void FixedUpdate()
        {
            if (!live || !session.IsAuthority || session.Room?.RaceId != raceId) return;
            RaceAuthority authority = session.GetAuthority();
            foreach (Vehicle vehicle in vehicles)
            {
                RaceMember d = vehicle.driver;
                Rigidbody body = vehicle.controller.RB;
                if (d.times[heat] != -2)
                {
                    if (!body.isKinematic) Park(body);
                    continue;
                }

                if (vehicle.waitingForSpace || body.position.y < single.FallHeight)
                {
                    TryRespawn(vehicle);
                    continue;
                }
                if (body.isKinematic) continue;

                Vector2 direction; bool jump;
                if (d.bot) DriveBot(vehicle, out direction, out jump);
                else
                {
                    var command = authority.Input(d.id);
                    direction = command != null && OnlineGame.Now - command.last < .36 ? command.direction : Vector2.zero;
                    jump = command?.jump == true;
                    if (command != null) command.jump = false;
                }

                vehicle.controller.ApplyDrive(new Vector3(direction.x, 0, direction.y), jump);
                d.position = body.position;
                d.rotation = body.rotation;
                d.segment = route != null ? route.NextSegment(d.checkpoint, body.position) : 0;
            }
        }

        private static void Park(Rigidbody body)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.isKinematic = true;
            body.detectCollisions = false;
        }

        internal bool TryRespawn(Vehicle vehicle)
        {
            Rigidbody body = vehicle.controller.RB;
            Vector3 forward = vehicle.spawnForward;
            Vector3 position = vehicle.spawn;
            if (!FreeSpawn(vehicle, position, out Vector3 safe) &&
                !FreeSpawn(vehicle, position + forward * 1.8f, out safe) &&
                !FreeSpawn(vehicle, position - forward * 1.8f, out safe) &&
                !FreeSpawn(vehicle, position + forward * 3.5f, out safe) &&
                !FreeSpawn(vehicle, position - forward * 3.5f, out safe))
            {
                if (!body.isKinematic) Park(body);
                vehicle.waitingForSpace = true;
                return false;
            }

            Vector3 previous = body.position;
            body.position = safe;
            body.isKinematic = false;
            body.detectCollisions = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            vehicle.waypoint = vehicle.safeWaypoint;
            vehicle.waitingForSpace = false;
            vehicle.driver.position = safe;
            vehicle.driver.rotation = body.rotation;
            vehicle.driver.respawnSequence++;
            if (cameraRig != null && vehicle == (spectated ?? local)) cameraRig.OnTargetObjectWarped(vehicle.controller.transform, safe - previous);
            return true;
        }

        private bool FreeSpawn(Vehicle vehicle, Vector3 point, out Vector3 safe)
        {
            safe = default;
            int hits = Physics.RaycastNonAlloc(point + Vector3.up * 1.25f, Vector3.down, spawnSurfaces, 3.6f,
                1 << 6, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit hit = spawnSurfaces[i];
                if (hit.rigidbody != null || hit.normal.y < .55f || hit.distance >= nearest) continue;
                nearest = hit.distance;
                safe = hit.point + Vector3.up * .62f;
            }
            if (float.IsPositiveInfinity(nearest) ||
                Physics.CheckSphere(safe, .51f, 1 << 6, QueryTriggerInteraction.Ignore)) return false;
            foreach (var other in vehicles)
                if (other != vehicle && other.controller.RB.detectCollisions &&
                    (other.controller.RB.position - safe).sqrMagnitude < 1.25f * 1.25f) return false;
            return true;
        }

        private void DriveBot(Vehicle vehicle, out Vector2 direction, out bool jump)
        {
            Rigidbody body = vehicle.controller.RB;
            if (route == null || route.waypoints.Length < 2)
            { direction = Vector2.zero; jump = false; return; }

            int next = Mathf.Clamp(vehicle.waypoint, 1, route.waypoints.Length - 1);
            Vector3 position = body.position;
            Vector3 target = route.waypoints[next];
            int minimum = Mathf.Max(1, vehicle.safeWaypoint);
            if (next > minimum)
            {
                int back = next - 1;
                Vector3 tangent = target - route.waypoints[back];
                if (Vector3.Dot(position-target, tangent) > 0 && next + 1 < route.waypoints.Length) next++;
            }
            while (next < route.waypoints.Length-1 && Vector3.Distance(position, route.waypoints[next]) < 3.6f) next++;
            target = route.waypoints[next];
            vehicle.waypoint = next;
            Vector3 delta = target - position;
            Vector3 horizontal = new(delta.x, 0, delta.z);
            Vector3 pace = horizontal.normalized * (vehicle.driver.slot == 1 ? 15f : 12.8f);
            Vector3 current = body.linearVelocity;
            Vector3 steering = pace - new Vector3(current.x, 0, current.z);
            if (horizontal.sqrMagnitude < 36f && next + 1 < route.waypoints.Length)
                steering += (route.waypoints[next + 1] - target).normalized * 2f;
            direction = new Vector2(steering.x, steering.z);
            if (direction.sqrMagnitude < 1f) direction = Vector2.zero;
            else direction = direction.normalized;

            Vector3 heading = horizontal.normalized;
            bool gap = !Physics.Raycast(position + heading * 4.1f + Vector3.up*.45f, Vector3.down, 2.1f, 1<<6, QueryTriggerInteraction.Ignore);
            jump = (gap || delta.y > 1.8f) && OnlineGame.Now - vehicle.botJump > 1.05;
            if (jump) vehicle.botJump = OnlineGame.Now;
        }

        // Test driver for RACE_BALL_AUTOPILOT: the same steering as the practice bots, computed from the replicated pose.
        private Vector3 autopilotPrevious, autopilotVelocity;
        private int autopilotWaypoint = 1;
        private double autopilotJump, autopilotReport;
        private bool autopilotSampled;

        private void SteerAutopilot(RaceMember driver, out Vector2 direction, out bool jump)
        {
            direction = Vector2.zero;
            jump = false;
            if (route == null || route.waypoints.Length < 2 || driver.position == Vector3.zero) return;
            Vector3 position = driver.position;
            float delta = Mathf.Max(Time.unscaledDeltaTime, .001f);
            if (autopilotSampled)
                autopilotVelocity = Vector3.Lerp(autopilotVelocity, (position - autopilotPrevious) / delta, 1f - Mathf.Exp(-4f * delta));
            autopilotPrevious = position;
            autopilotSampled = true;

            Vector3[] points = route.waypoints;
            int best = -1;
            float nearest = float.PositiveInfinity;
            for (int i = Mathf.Max(0, autopilotWaypoint - 4); i < Mathf.Min(points.Length, autopilotWaypoint + 12); i++)
            {
                float distance = (points[i] - position).sqrMagnitude;
                if (distance < nearest) { nearest = distance; best = i; }
            }
            if (best < 0 || nearest > 25f * 25f)
                for (int i = 0; i < points.Length; i++)
                {
                    float distance = (points[i] - position).sqrMagnitude;
                    if (distance < nearest) { nearest = distance; best = i; }
                }
            int next = Mathf.Min(best + 1, points.Length - 1);
            while (next < points.Length - 1 && Vector3.Distance(position, points[next]) < 3.6f) next++;
            autopilotWaypoint = next;

            Vector3 offset = points[next] - position;
            Vector3 horizontal = new(offset.x, 0, offset.z);
            Vector3 steering = horizontal.normalized * 13f - new Vector3(autopilotVelocity.x, 0, autopilotVelocity.z);
            if (horizontal.sqrMagnitude < 36f && next + 1 < points.Length) steering += (points[next + 1] - points[next]).normalized * 2f;
            direction = new Vector2(steering.x, steering.z);
            direction = direction.sqrMagnitude < 1f ? Vector2.zero : direction.normalized;

            Vector3 heading = horizontal.normalized;
            bool gap = !Physics.Raycast(position + heading * 4.1f + Vector3.up * .45f, Vector3.down, 2.1f, 1 << 6, QueryTriggerInteraction.Ignore);
            jump = (gap || offset.y > 1.8f) && OnlineGame.Now - autopilotJump > 1.05;
            if (jump) autopilotJump = OnlineGame.Now;
        }

        private void LateUpdate()
        {
            if (session == null || session.IsAuthority || session.Room?.RaceId != raceId) return;
            float blend = 1f - Mathf.Exp(-13f * Time.unscaledDeltaTime);
            foreach (Vehicle vehicle in vehicles)
            {
                RaceMember sample = Array.Find(session.Room.players, p => p.id == vehicle.driver.id);
                if (sample == null || sample.position == Vector3.zero) continue;
                vehicle.driver = sample;
                Transform visual = vehicle.controller.transform;
                if (!vehicle.receivedPose || vehicle.lastRespawn != sample.respawnSequence)
                {
                    Vector3 delta = sample.position - visual.position;
                    visual.SetPositionAndRotation(sample.position, sample.rotation);
                    if (cameraRig != null && vehicle == (spectated ?? local)) cameraRig.OnTargetObjectWarped(visual, delta);
                    vehicle.lastRespawn = sample.respawnSequence;
                    vehicle.receivedPose = true;
                }
                else visual.SetPositionAndRotation(Vector3.Lerp(visual.position,sample.position,blend),Quaternion.Slerp(visual.rotation,sample.rotation,blend));
            }

            if (obstacleTargets == null || obstacleTargets.Length != movers.Length) return;
            for (int i = 0; i < movers.Length; i++)
            {
                Transform target = movers[i].transform;
                var server = obstacleTargets[i];
                target.SetPositionAndRotation(Vector3.Lerp(target.position,server.position,blend),
                    Quaternion.Slerp(target.rotation,server.rotation,blend));
            }
        }

        public TransformSample[] ObstacleSnapshot() => movers == null ? null : movers.Select(mover => new TransformSample
        { position = mover.transform.position, rotation = mover.transform.rotation }).ToArray();

        public void ApplySnapshot(TransformSample[] samples) => obstacleTargets = samples;

        internal void Gate(TrackGate gate, Rigidbody body)
        {
            if (!live || !session.IsAuthority || body == null) return;
            Vehicle vehicle = vehicles.Find(v => v.controller.RB == body);
            if (vehicle == null || vehicle.driver.times[heat] != -2) return;
            RaceMember member = vehicle.driver;
            int reached = gate.CheckpointIndex;
            if (reached == 0)
            {
                if (route == null || member.checkpoint == route.required)
                {
                    session.GetAuthority().Finish(member);
                    if (member.times[heat] >= 0 && !body.isKinematic) Park(body);
                }
            }
            else if (reached == member.checkpoint + 1)
            {
                member.checkpoint = reached;
                Vector3 spawn = gate.RespawnPosition;
                if (gate.TryGetComponent(out BoxCollider trigger))
                {
                    float width = trigger.size.x * Mathf.Abs(gate.transform.lossyScale.x);
                    float spacing = Mathf.Min(1.65f, width * .24f);
                    int slot = (member.slot + heat) % vehicles.Count;
                    spawn += gate.transform.right * ((slot - (vehicles.Count - 1) * .5f) * spacing);
                }
                vehicle.spawn = spawn;
                vehicle.spawnForward = Vector3.ProjectOnPlane(gate.transform.forward, Vector3.up).normalized;
                vehicle.safeWaypoint = vehicle.waypoint;
            }
        }

        public void ExitRace() { session.Leave(true); SetCursor(false); }
        internal static void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
        private void OnDestroy() { hud?.Dispose(); }
    }
}
