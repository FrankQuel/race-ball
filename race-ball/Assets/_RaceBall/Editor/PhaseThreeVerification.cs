using System;
using System.Collections;
using System.IO;
using System.Linq;
using RaceBall.Gameplay;
using RaceBall.StageTwo;
using TMPro;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RaceBall.StageThree.Editor
{
    [InitializeOnLoad]
    internal static class PhaseThreeVerification
    {
        private const string RunKey = "Race Ball Phase 3 play";
        private static IEnumerator check;
        private static double timeout;
        private static string error;

        static PhaseThreeVerification()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(RunKey,false)) return;
                check = Play();
                timeout = EditorApplication.timeSinceStartup + 200;
                Application.logMessageReceived += Observe;
                EditorApplication.update += Tick;
            };
        }

        public static void Run()
        {
            Environment.SetEnvironmentVariable("RACE_BALL_ENV","development");
            CoreAndScenes();
            PhaseFiveVerification.CheckAuthority();
            PhaseSixVerification.CheckEntryAndServer();
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.OpenScene("Assets/_RaceBall/Scenes/Menus/TitleScreen.unity");
            var view=EditorWindow.GetWindow(typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView"));
            view.position=new Rect(40,40,1280,748);
            SessionState.SetBool(RunKey,true);
            EditorApplication.EnterPlaymode();
        }

        private static void CoreAndScenes()
        {
            double time=0;
            var server=new RaceAuthority(()=>time,115);
            int calls=0;
            string resultPath = Path.Combine(Path.GetTempPath(), "RaceBall3-RankingCheck-" + Guid.NewGuid(), "results.json");
            var ranking = new AuthorityStore(resultPath);
            var driverOne = ranking.Authenticate("", "Vega", out _).id;
            var driverTwo = ranking.Authenticate("", "Vector", out _).id;
            var driverThree = ranking.Authenticate("", "Apex", out _).id;
            server.ValidateResult += room =>
            {
                calls++;
                ranking.Commit(OfficialResult.Capture(room), false);
                ranking.Commit(OfficialResult.Capture(room), false);
            };
            Require(server.Join(driverOne,"Vega",0,"queue","")==null,"ranked join 1/3");
            Require(server.Join(driverTwo,"Vector",0,"queue","")==null,"ranked join 2/3");
            Require(server.Join(driverThree,"Apex",0,"queue","")==null&&server.Room.phase==SessionPhase.Loading,"ranked auto start exactly 3");
            Require(server.Join("p4","Extra",0,"queue","")!=null,"fourth entrant rejected");
            for(int heat=0;heat<4;heat++)
            {
                Require(server.Room.track==heat&&server.Room.players.Length==3,"same tournament roster and track order "+heat);
                server.AuthorityLoaded();
                foreach(var player in server.Room.players)
                    server.Command(player.id,new SessionMessage{type="loaded",id=server.Room.RaceId,value=heat});
                server.Tick();
                time=server.Room.startsAt+time/100+3;
                server.Finish(server.Room.players[0]);
                server.Finish(server.Room.players[1]);
                time+=1;
                if(heat==3)server.Remove(driverThree,true);
                else server.Finish(server.Room.players[2]);
                server.Tick();
                if(heat<3){time+=8;server.Tick();}
            }

            var score=RaceStandings.Score(server.Room,true);
            Require(calls==1&&score[0].place==1&&score[1].place==1&&!score[2].completed
                && RaceStandings.Points(score[0].place)==100,"shared place, DNF and one authoritative ranking result");
            var restored = new AuthorityStore(resultPath);
            Require(restored.Find(driverOne).points == 100 && restored.Find(driverTwo).wins == 1
                && restored.Find(driverOne).completed == 1 && restored.Find(driverThree).points == 0
                && restored.Find(driverOne).tournaments == 1,
                "completed tournament rewards persist, tied winners score, duplicate result is ignored");
            for(int i=0;i<4;i++)
            {
                string sceneName=$"Track{i+1:00}";
                var scene=EditorSceneManager.OpenScene("Assets/_RaceBall/Scenes/Tracks/"+sceneName+".unity");
                var route=Object.FindAnyObjectByType<TrackRoute>();
                var gates=Object.FindObjectsByType<TrackGate>();
                Require(route!=null && route.waypoints.Length>70 && route.required>10 &&
                    gates.Count(g=>g.name.StartsWith("Shortcut checkpoint",StringComparison.Ordinal))==2 &&
                    Enumerable.Range(1,route.required).All(id=>gates.Any(g=>g.CheckpointIndex==id)),
                    sceneName+" full route metadata, ordered mandatory gates and two authorized shortcuts");
                PhaseSixVerification.CheckRoad(route, i);
                var race = Object.FindAnyObjectByType<TrackRace>();
                CircuitCorrections.Check(route, race, gates);
                if (i is 0 or 2) CircuitCorrections.CheckCenteredStart(route, race);
                Require(route.transform.Find("Refined track surface/Rounded driving deck/Legacy approaches") == null,
                    sceneName + " keeps the existing jumps without added road links");
                var refined = route.transform.Find("Refined track surface");
                Require(refined != null && refined.GetComponentsInChildren<MeshCollider>().Length > 10 &&
                    refined.GetComponentsInChildren<MeshCollider>().All(c => c.sharedMesh == c.GetComponent<MeshFilter>().sharedMesh) &&
                    route.GetComponentsInChildren<TextMesh>().All(t => !t.text.Contains("SHORTCUT", StringComparison.OrdinalIgnoreCase)),
                    sceneName + " refined driving meshes match the colliders and visible shortcut labels are absent");
                if (i is 1 or 3)
                {
                    var junction = gates.Single(g => g.name == "Finish Trigger");
                    Vector3 position = route.checkpoints[junction.CheckpointIndex];
                    Vector3 direction = junction.transform.forward;
                    Physics.SyncTransforms();
                    bool oldDeck = Physics.RaycastAll(position - direction * 5f + Vector3.up * 2f,
                        Vector3.down, 4f, 1 << 6, QueryTriggerInteraction.Ignore)
                        .Any(hit => hit.collider.GetComponentInParent<TrackRoute>() == null);
                    bool newDeck = Physics.RaycastAll(position + direction * 7f + Vector3.up * 2f,
                        Vector3.down, 4f, 1 << 6, QueryTriggerInteraction.Ignore)
                        .Any(hit => hit.collider.GetComponentInParent<TrackRoute>() == route);
                    Require(oldDeck && newDeck, sceneName + " legacy and extended track support at aligned junction");
                }
                foreach(var root in scene.GetRootGameObjects())
                    foreach(var child in root.GetComponentsInChildren<Transform>(true))
                        if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(child.gameObject)>0)
                            throw new Exception("Missing script in "+sceneName+" on "+child.name);
            }
        }

        private static void Observe(string condition,string stack,LogType type)
        {
            if(type is LogType.Error or LogType.Exception or LogType.Assert)error??=condition;
        }

        private static void Tick()
        {
            try
            {
                if(error!=null)throw new Exception(error);
                if(EditorApplication.timeSinceStartup>timeout)throw new TimeoutException("Race Ball play validation timed out.");
                if(check.MoveNext())return;
                Debug.Log("RACEBALL STAGE THREE PLAY MODE PASSED");
                Exit(0);
            }
            catch(Exception exception){Application.logMessageReceived-=Observe;Debug.LogException(exception);Exit(1);}
        }

        private static void Exit(int code)
        {
            EditorApplication.update-=Tick;
            Application.logMessageReceived-=Observe;
            SessionState.EraseBool(RunKey);
            EditorApplication.Exit(code);
        }

        private static IEnumerator Play()
        {
            foreach(var frame in Wait(.5))yield return frame;
            var keyboard=InputSystem.AddDevice<Keyboard>();
            Require(SceneManager.GetActiveScene().name == "TitleScreen", "Play Mode opens Title Screen");
            foreach (var frame in Press(keyboard, Key.Enter)) yield return frame;
            foreach (var frame in Until(() => GameObject.Find("Player Profile Overlay") != null, "Enter opens the player profile")) yield return frame;
            var profile = GameObject.Find("Player name").GetComponent<TMP_InputField>();
            if (string.IsNullOrEmpty(profile.text)) profile.text = "QA Driver";
            Click("CONTINUE");
            foreach (var frame in Until(() => SceneManager.GetActiveScene().name == "MainMenu" &&
                !SceneTransitionManager.Busy, "profile confirmation opens Main Menu")) yield return frame;
            Click("BallCustomization Button");
            foreach (var frame in Until(() => GameObject.Find("BallCustomization") != null &&
                Object.FindAnyObjectByType<BallPreview>() != null, "existing skin menu and 3D preview open")) yield return frame;
            Object.FindAnyObjectByType<FrontEnd>().GoHome();
            foreach (var frame in Wait(.35)) yield return frame;
            Click("Settings Button");
            foreach (var frame in Until(() => GameObject.Find("Settings") != null, "existing settings open from the main menu")) yield return frame;
            Object.FindAnyObjectByType<FrontEnd>().GoHome();
            foreach (var frame in Wait(.35)) yield return frame;
            Click("OnlineMultiplayer Button");
            foreach(var frame in Wait(.40))yield return frame;
            var game=OnlineGame.Current;
            Capture("OnlineMenu");
            foreach(var frame in Wait(.15))yield return frame;
            Click("JOIN ROOM");
            Require(game.Feedback.Contains("six-character"),"empty code is rejected");
            var code=GameObject.Find("ROOM CODE").GetComponent<TMP_InputField>();
            code.text="FFFFFF";
            Click("JOIN ROOM");
            Require(game.Feedback.Contains("not found"),"invalid room code does not join");
            Click("CREATE ROOM");
            foreach(var frame in Until(()=>GameObject.Find("OnlineLobby")!=null,"private lobby opens"))yield return frame;
            foreach(var frame in Wait(.40))yield return frame;
            Require(game.Room.code.Length==6 && game.Room.players.Length==1,"short room code and first occupant");
            game.PracticeBot();
            game.PracticeBot();
            game.PracticeBot();
            Require(game.Room.players.Length==3,"three-driver cap enforced in simulator");
            foreach(var frame in Wait(.45))yield return frame;
            Capture("Lobby");
            foreach(var frame in Wait(.12))yield return frame;
            Require(Object.FindObjectsByType<BallPreview>().Length==3,"three real viewport renderers in the room");
            game.Command("ready",ready:true);
            game.PracticeChange(1,true);game.PracticeChange(2,true);
            game.Command("track",1);
            Require(game.Room.players.All(p=>!p.ready),"changing the track resets readiness");
            game.Command("track",0);
            Click("READY");
            game.PracticeChange(1,true);game.PracticeChange(2,true);
            foreach(var frame in Wait(.15))yield return frame;
            Click("START RACE");
            foreach(var frame in Until(()=>SceneManager.GetActiveScene().name=="Track01"&&!SceneTransitionManager.Busy,"shared track opens"))yield return frame;
            Require(Object.FindAnyObjectByType<NetworkTrack>()!=null&&Object.FindObjectsByType<MarbleController>().Length==3,"shared scene and three physical player balls");
            foreach (var frame in CheckStartingGrid(game, 3)) yield return frame;
            foreach(var frame in Until(()=>game.Room.phase==SessionPhase.Racing&&game.ServerClock>=game.Room.startsAt,"launch follows common countdown"))yield return frame;
            Vector3 botStart=game.Room.players[1].position;
            foreach(var frame in Wait(1.35))yield return frame;
            Require(Vector3.Distance(game.Room.players[1].position,botStart)>3,"bot drives with real physics");
            Require(!GameObject.Find("Starting grid camera").GetComponent<Unity.Cinemachine.CinemachineCamera>().enabled,
                "camera returns to the driver after the countdown");
            foreach (var frame in CheckOnlineInput(keyboard, "private race")) yield return frame;
            foreach (var frame in CheckContacts(game, 3)) yield return frame;
            foreach (var frame in CheckOccupiedRespawn(game)) yield return frame;
            var network=Object.FindAnyObjectByType<NetworkTrack>();
            var controller=Object.FindObjectsByType<MarbleController>().Single(x=>x.name.EndsWith(RaceSave.DisplayName,StringComparison.Ordinal));
            var finish=Object.FindObjectsByType<TrackGate>().Single(g=>g.CheckpointIndex==0);
            network.Gate(finish,controller.RB);
            Require(game.LocalPlayer.times[0]==-2,"finish without mandatory gates is rejected");
            var gates = Object.FindObjectsByType<TrackGate>();
            var branch = gates.Where(g => g.name.StartsWith("Shortcut checkpoint", StringComparison.Ordinal))
                .OrderBy(g => g.CheckpointIndex).First();
            network.Gate(branch, controller.RB);
            Require(game.LocalPlayer.checkpoint == 0, "an early branch cannot skip mandatory checkpoints");
            for (int i = 1; i < branch.CheckpointIndex; i++)
                network.Gate(gates.First(g => g.CheckpointIndex == i &&
                    !g.name.StartsWith("Shortcut checkpoint", StringComparison.Ordinal)), controller.RB);
            Place(controller.RB, branch.transform.position + Vector3.up * .62f, Vector3.zero);
            foreach (var frame in Until(() => game.LocalPlayer.checkpoint == branch.CheckpointIndex,
                "the alternate-route trigger validates the correct shared checkpoint")) yield return frame;
            game.Leave(true);
            foreach(var frame in Until(()=>SceneManager.GetActiveScene().name=="MainMenu"&&!SceneTransitionManager.Busy,"exit keeps later menus responsive"))yield return frame;
            Click("OnlineMultiplayer Button");
            foreach (var frame in Wait(.4)) yield return frame;
            Click("CREATE ROOM");
            foreach (var frame in Until(() => GameObject.Find("OnlineLobby") != null, "new private lobby opens")) yield return frame;
            foreach (var frame in Wait(.4)) yield return frame;
            game.PracticeBot();
            game.PracticeChange(1, true);
            Click("READY");
            foreach (var frame in Wait(.15)) yield return frame;
            Click("START RACE");
            foreach (var frame in Until(() => SceneManager.GetActiveScene().name == "Track01" &&
                !SceneTransitionManager.Busy, "two-driver track opens")) yield return frame;
            foreach (var frame in CheckStartingGrid(game, 2)) yield return frame;
            foreach (var frame in Until(() => game.ServerClock > game.Room.startsAt + .25, "two-driver race launches")) yield return frame;
            foreach (var frame in CheckContacts(game, 2)) yield return frame;
            game.Leave(true);
            foreach (var frame in Until(() => SceneManager.GetActiveScene().name == "MainMenu" &&
                !SceneTransitionManager.Busy, "two-driver race returns to main menu")) yield return frame;
            Click("GlobalRanking Button");
            foreach (var frame in Until(() => game.Room?.ranked == true && game.Room.players.Length == 1, "ranked lobby is ready")) yield return frame;
            game.PracticeBot();
            game.PracticeBot();
            foreach (var frame in Until(() => SceneManager.GetActiveScene().name == "Track01" &&
                !SceneTransitionManager.Busy && game.Room.phase == SessionPhase.Racing &&
                game.ServerClock > game.Room.startsAt + .25, "ranked race starts with three drivers")) yield return frame;
            game.PracticeConditions(120, 8);
            foreach (var frame in CheckOnlineInput(keyboard, "ranked race with simulated input delay and loss")) yield return frame;
            game.PracticeConditions(0, 0);
            for (int heat = 0; heat < 4; heat++)
            {
                int round = heat;
                foreach (var frame in Until(() => game.Room?.heat == round && game.Room.phase == SessionPhase.Racing &&
                    !SceneTransitionManager.Busy && game.ServerClock > game.Room.startsAt + .25,
                    "ranked heat launches " + (round + 1))) yield return frame;
                if (round >= 2)
                    foreach (var frame in PhaseSixVerification.CheckShuttleRide(game, round + 1)) yield return frame;
                var authority = game.GetAuthority();
                var track = Object.FindAnyObjectByType<NetworkTrack>();
                var gatesOnTrack = Object.FindObjectsByType<TrackGate>();
                var localBall = Object.FindObjectsByType<MarbleController>()
                    .Single(ball => ball.name == "Race Ball · " + game.LocalPlayer.name);
                foreach (var gate in gatesOnTrack.Where(gate => gate.CheckpointIndex > 0
                    && !gate.name.StartsWith("Shortcut checkpoint", StringComparison.Ordinal))
                    .OrderBy(gate => gate.CheckpointIndex))
                    track.Gate(gate, localBall.RB);
                var goal = gatesOnTrack.Single(gate => gate.CheckpointIndex == 0);
                Vector3 edge = ApproachFinish(goal, round % 2 == 0 ? .36f : -.36f);
                Place(localBall.RB, edge, goal.transform.forward * 10f);
                foreach (var frame in Until(() => game.LocalPlayer.times[round] >= 0,
                    "physical finish trigger registers near the side of track " + (round + 1))) yield return frame;
                foreach (var frame in Wait(.3)) yield return frame;
                Require(track.Spectated != null && game.Room.phase == SessionPhase.Racing &&
                    RaceAudio.Instance.PlayingCue == RaceCatalog.Current.tracks[round].music,
                    "finisher spectates a live driver while race music continues");
                foreach (var driver in game.Room.players.Where(player => player.bot)) authority.Finish(driver);
                foreach (var frame in Until(() => RaceAudio.Instance.PlayingCue == RaceCatalog.Current.resultsMusic,
                    "official results select the results cue")) yield return frame;
            }

            foreach (var frame in Until(() => SceneManager.GetActiveScene().name == "AwardsCeremony" &&
                Object.FindAnyObjectByType<AwardsCeremony>() != null && !SceneTransitionManager.Busy,
                "ranked finals lead to the 3D awards scene")) yield return frame;
            Require(GameObject.Find("Podium 2") != null && RaceAudio.Instance.PlayingCue == RaceCatalog.Current.awardsMusic,
                "awards includes podium models and plays its own cue");
            foreach (var frame in Wait(1.7)) yield return frame;
            ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetTempPath(), "RaceBall5-Awards.png"));
            foreach (var frame in Until(() => game.Room?.phase == SessionPhase.Vote &&
                GameObject.Find("Rematch vote") != null, "competitive rematch follows the awards")) yield return frame;
            Click("NO");
            foreach (var frame in Until(() => SceneManager.GetActiveScene().name == "MainMenu" &&
                GameObject.Find("Competitive waiting room") != null && !SceneTransitionManager.Busy,
                "declining the rematch returns to competitive waiting without queuing")) yield return frame;
            Require(game.Room == null && RaceAudio.Instance.PlayingCue == RaceCatalog.Current.lobbyMusic,
                "competitive waiting stays out of matchmaking and uses lobby music");
            game.Leave(true);
            Object.FindAnyObjectByType<FrontEnd>().GoHome();

            foreach (var frame in Until(() => SceneManager.GetActiveScene().name == "MainMenu" &&
                !SceneTransitionManager.Busy, "ranked race returns to main menu")) yield return frame;
            Click("SinglePlayer Button");
            foreach(var frame in Wait(.4))yield return frame;
            Click("Neon Skyway");
            foreach(var frame in Until(()=>SceneManager.GetActiveScene().name=="Track01"&&!SceneTransitionManager.Busy,"single player opens the updated route"))yield return frame;
            Require(Object.FindAnyObjectByType<NetworkTrack>()==null,"solo race stays off the services");
            Require(RaceAudio.Instance.PlayingCue == null, "solo countdown plays no racing music");
            var race=Object.FindAnyObjectByType<TrackRace>();
            foreach(var frame in Until(()=>race.Running,"solo countdown releases the player"))yield return frame;
            var soloFinish = Object.FindObjectsByType<TrackGate>().Single(gate => gate.CheckpointIndex == 0);
            Place(race.Player.RB, ApproachFinish(soloFinish, -.32f), soloFinish.transform.forward * 10f);
            foreach (var frame in Until(() => Object.FindObjectsByType<TMP_Text>()
                .Any(label => label.text.Contains("MISSED CHECKPOINT 1")), "solo finish explains a missed checkpoint")) yield return frame;
            Require(!race.Finished, "solo finish requires all checkpoints");
            foreach(var frame in Press(keyboard,Key.Escape))yield return frame;
            var cue = RaceCatalog.Current.tracks[0].music;
            Require(race.Paused && Time.timeScale == 0 && RaceAudio.Instance.PlayingCue == cue,
                "single-player pause freezes race while retaining the track cue");
        }

        private static Vector3 ApproachFinish(TrackGate gate, float side)
        {
            var trigger = gate.GetComponent<BoxCollider>();
            Vector3 local = trigger.center + new Vector3(trigger.size.x * side, 0, -trigger.size.z * .62f);
            Vector3 position = gate.transform.TransformPoint(local);
            if (Physics.Raycast(position + Vector3.up * 2f, Vector3.down, out var floor, 10f, 1 << 6,
                QueryTriggerInteraction.Ignore))
                position.y = floor.point.y + .57f;
            return position;
        }

        private static IEnumerable CheckOnlineInput(Keyboard keyboard, string race)
        {
            var timer = GameObject.Find("Shared race HUD").GetComponentsInChildren<TMP_Text>()
                .Single(text => text.name == "00:00.000");
            string before = timer.text;
            foreach (var frame in Press(keyboard, Key.Escape)) yield return frame;
            foreach (var frame in Press(keyboard, Key.R)) yield return frame;
            foreach (var frame in Wait(.24)) yield return frame;
            Require(GameObject.Find("RACE MENU") == null && GameObject.Find("Online Settings") == null &&
                Time.timeScale == 1 && string.CompareOrdinal(timer.text, before) > 0,
                race + ": ESC and R leave the race and timer active");
            var game = OnlineGame.Current;
            var driver = GameObject.Find("Race Ball · " + game.LocalPlayer.name).GetComponent<MarbleController>().RB;
            Vector3 start = driver.position;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.UpArrow));
            foreach (var frame in Wait(.62)) yield return frame;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Require(Vector3.ProjectOnPlane(driver.position - start, Vector3.up).magnitude > .32f,
                race + ": movement input still drives the local marble");
        }

        private static IEnumerable CheckContacts(OnlineGame game, int count)
        {
            var bodies = game.Room.players.Select(driver => GameObject.Find("Race Ball · " + driver.name)
                .GetComponent<MarbleController>().RB).ToArray();
            var sphere = bodies[0].GetComponent<SphereCollider>();
            Require(bodies.Length == count && bodies.All(body => !body.isKinematic && body.detectCollisions &&
                body.mass == bodies[0].mass && body.GetComponent<SphereCollider>().radius == sphere.radius &&
                body.GetComponent<SphereCollider>().sharedMaterial == sphere.sharedMaterial &&
                body.GetComponentsInChildren<Collider>().Length == bodies[0].GetComponentsInChildren<Collider>().Length),
                $"{count} drivers share identical physical properties and active colliders");

            var route = Object.FindAnyObjectByType<TrackRoute>();
            Vector3 forward = route.startForward;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            Vector3 center = GridFloor();
            RaceMember[] bots = game.Room.players.Where(p => p.bot).ToArray();
            var contact = new bool[count, count];
            foreach (var bot in bots) bot.bot = false;
            foreach (var body in bodies) body.GetComponent<SphereCollider>().providesContacts = true;
            Physics.ContactEvent += Record;
            try
            {
                Place(bodies[0], center - side * 1.65f, side * 14);
                Place(bodies[1], center, Vector3.zero);
                if (count == 3) Place(bodies[2], center + side * 1.08f, Vector3.zero);
                foreach (var frame in Wait(.35)) yield return frame;
                Require(contact[0, 1] && (count != 3 || contact[1, 2]),
                    $"{count} bodies transfer an actual lateral impact through the grid");

                Array.Clear(contact, 0, contact.Length);
                Place(bodies[0], center - forward * 1.45f, forward * 10);
                Place(bodies[1], center + forward * 1.45f, -forward * 10);
                if (count == 3) Place(bodies[2], center + side * 2.3f, Vector3.zero);
                foreach (var frame in Wait(.27)) yield return frame;
                Require(contact[0, 1] && Vector3.Dot(bodies[1].position - bodies[0].position, forward) > .6f,
                    $"{count}-driver session resolves a head-on collision without marbles crossing");
                if (count == 3)
                {
                    var gate = route.GetComponentsInChildren<TrackGate>().First(g => g.name.StartsWith("Main checkpoint"));
                    var branch = route.GetComponentsInChildren<TrackGate>().First(g => g.name.StartsWith("Shortcut checkpoint"));
                    var hazard = route.GetComponentsInChildren<TrackMover>().First(m => m.name == "Synchronized obstacle");
                    foreach (var frame in ContactAt("curve", gate.transform, -.6f)) yield return frame;
                    foreach (var frame in ContactAt("narrow bridge", branch.transform, -2.2f)) yield return frame;
                    foreach (var frame in ContactAt("ramp near an obstacle", hazard.transform, -4.5f)) yield return frame;
                }
            }
            finally
            {
                Physics.ContactEvent -= Record;
                foreach (var bot in bots) bot.bot = true;
            }

            IEnumerable ContactAt(string section, Transform marker, float offset)
            {
                Vector3 along = Vector3.ProjectOnPlane(marker.forward, Vector3.up).normalized;
                Vector3 location = marker.position + along * offset;
                Vector3 left = OnSurface(location - along * 1.34f);
                Vector3 right = OnSurface(location + along * 1.34f);
                Array.Clear(contact, 0, contact.Length);
                Place(bodies[2], center, Vector3.zero);
                Place(bodies[0], left, along * 11f);
                Place(bodies[1], right, -along * 11f);
                foreach (var frame in Wait(.32)) yield return frame;
                Require(contact[0, 1], $"physical contact on {section}");
                if (section == "narrow bridge") Capture("CourseContact");
            }

            Vector3 OnSurface(Vector3 point)
            {
                var faces = Physics.RaycastAll(point + Vector3.up * 3.3f, Vector3.down, 7.6f, 1 << 6,
                    QueryTriggerInteraction.Ignore);
                var floor = faces.Where(hit => hit.rigidbody == null && hit.normal.y > .65f)
                    .OrderBy(hit => Mathf.Abs(hit.point.y - point.y)).First();
                return floor.point + Vector3.up * .59f;
            }

            void Record(PhysicsScene scene, NativeArray<ContactPairHeader>.ReadOnly buffer)
            {
                foreach (var header in buffer)
                {
                    int a = Array.IndexOf(bodies, header.body as Rigidbody);
                    int b = Array.IndexOf(bodies, header.otherBody as Rigidbody);
                    if (a < 0 || b < 0) continue;
                    for (int i = 0; i < header.pairCount; i++)
                    {
                        if (header.GetContactPair(i).impulseSum.sqrMagnitude < .005f) continue;
                        contact[a, b] = contact[b, a] = true;
                    }
                }
            }
        }

        private static IEnumerable CheckOccupiedRespawn(OnlineGame game)
        {
            var route = Object.FindAnyObjectByType<TrackRoute>();
            int count = game.Room.players.Length;
            var local = GameObject.Find("Race Ball · " + game.LocalPlayer.name).GetComponent<MarbleController>().RB;
            var other = game.Room.players.First(player => player.bot);
            var blocker = GameObject.Find("Race Ball · " + other.name).GetComponent<MarbleController>().RB;
            Vector3 reserved = route.Spawn(GridFloor(), game.LocalPlayer.slot, count);
            Place(blocker, reserved, Vector3.zero);
            Place(local, reserved - Vector3.up * 125, Vector3.zero);
            int previous = game.LocalPlayer.respawnSequence;
            foreach (var frame in Until(() => game.LocalPlayer.respawnSequence > previous, "fall attempts a safe respawn")) yield return frame;
            Require((local.position - blocker.position).sqrMagnitude > 1.2f * 1.2f && local.detectCollisions,
                "occupied start slot uses a clear fallback and physical collisions resume");
        }

        private static Vector3 GridFloor()
        {
            var panel = GameObject.Find("Starting platform").GetComponent<BoxCollider>();
            return panel.transform.TransformPoint(panel.center + Vector3.up * (panel.size.y * .5f + .53f));
        }

        private static void Place(Rigidbody body, Vector3 position, Vector3 velocity)
        {
            body.position = position;
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.zero;
        }

        private static IEnumerable CheckStartingGrid(OnlineGame game, int count)
        {
            var overlay = GameObject.Find("Synchronized countdown").GetComponent<Image>();
            foreach (var frame in Until(() => overlay.enabled && overlay.color.a > .7f &&
                game.ServerClock < game.Room.startsAt - 1, $"countdown is visible for {count} drivers")) yield return frame;
            var drivers = Object.FindObjectsByType<MarbleController>();
            var camera = Camera.main;
            var positions = drivers.Select(driver => driver.transform.position).ToArray();
            var projected = positions.Select(camera.WorldToViewportPoint).OrderBy(point => point.x).ToArray();
            Require(drivers.Length == count && drivers.All(driver => driver.RB.isKinematic &&
                Vector3.Distance(driver.transform.position, driver.RB.position) < .01f &&
                driver.GetComponentsInChildren<Renderer>().Any(renderer => renderer.enabled)),
                $"{count} visible models stay at their physics start positions");
            Require(projected.All(point => point.z > 0 && point.x > .06f && point.x < .94f &&
                point.y > .06f && point.y < .94f) &&
                projected.Zip(projected.Skip(1), (left, right) => right.x - left.x).All(gap => gap > .06f),
                $"{count} drivers are in frame and visibly separated");
            Require(positions.All(position => !RectTransformUtility.RectangleContainsScreenPoint(overlay.rectTransform,
                camera.WorldToScreenPoint(position + Vector3.up * .5f))),
                $"countdown graphic stays above all {count} drivers");
            Capture($"StartingGrid{count}");
            foreach (var frame in Wait(.2)) yield return frame;
            Require(drivers.Select((driver, index) => Vector3.Distance(driver.transform.position, positions[index]))
                .All(distance => distance < .01f), $"{count} drivers hold their positions before GO");
        }

        public static void Build()
        {
            string directory = Environment.GetEnvironmentVariable("RACE_BALL_BUILD_DIR");
            if (string.IsNullOrWhiteSpace(directory)) directory = Path.Combine(Path.GetTempPath(), "RaceBall5-Windows");
            Directory.CreateDirectory(directory);
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray(),
                locationPathName=Path.Combine(directory,"RaceBall.exe"),target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
            Require(report.summary.result==UnityEditor.Build.Reporting.BuildResult.Succeeded,"Windows build");
            Debug.Log($"RACEBALL BUILD {report.summary.totalSize} bytes, {report.summary.totalWarnings} warnings");
        }

        private static IEnumerable Press(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(key));
            foreach(var f in Wait(.10))yield return f;
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());
            foreach(var f in Wait(.15))yield return f;
        }
        private static IEnumerable Until(Func<bool> condition,string label)
        {
            double end=EditorApplication.timeSinceStartup+15;
            while(!condition()&&EditorApplication.timeSinceStartup<end)yield return null;
            Require(condition(),label);
        }
        private static IEnumerable Wait(double seconds)
        {
            double end=EditorApplication.timeSinceStartup+seconds;
            while(EditorApplication.timeSinceStartup<end)yield return null;
        }
        private static void Capture(string name)=>ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetTempPath(),"RaceBall3-"+name+".png"));
        private static void Click(string name)
        {
            Button b=Object.FindObjectsByType<Button>().FirstOrDefault(x=>x.name==name);
            Require(b!=null&&b.interactable,name+" interactable");
            b.onClick.Invoke();
        }
        private static void Require(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException(label);
            Debug.Log("PASS: "+label);
        }
    }
}
