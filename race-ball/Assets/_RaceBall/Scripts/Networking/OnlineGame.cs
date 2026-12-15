using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using RaceBall.Gameplay;
using RaceBall.StageTwo;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RaceBall.StageThree
{
    public sealed class OnlineGame : MonoBehaviour
    {
        private sealed class Peer
        {
            public TlsSessionLink link;
            public string id;
            public RankingRow account;
            public double joined, rateStart;
            public int rate;
        }

        private static OnlineGame instance;
        private readonly List<Peer> peers = new();
        private readonly List<RaceAuthority> rankedLobbies = new();
        private RaceAuthority authority;
        private ICompetitiveRepository store;
        private TcpListener listener;
        private X509Certificate2 certificate;
        private ISessionLink link;
        private string pendingCommand, pendingCode, tokenFile, localId, sessionTarget, requestedScene;
        private string endpoint, fingerprint;
        private int endpointPort, inputSequence;
        private double lastPing, lastSend, simBroadcast, offset, bestPing = 10d, retryAt, retryUntil;
        private double simulatedLatency;
        private int simulatedLoss;
        private bool localSession, waiting, leaving, reconnecting, authenticated, closing;
        private NetworkTrack runtime;
        private RaceRoom room;
        private RankingRow[] board = Array.Empty<RankingRow>();
        private string feedback = "";

        public static OnlineGame Current
        {
            get
            {
                if (instance != null) return instance;
                var root = new GameObject("Race Ball Online Session");
                DontDestroyOnLoad(root);
                return instance = root.AddComponent<OnlineGame>();
            }
        }

        public static OnlineGame Existing => instance;
        public RaceRoom Room => room;
        public RankingRow[] Board => board;
        public string LocalId => localId;
        public string Feedback => feedback;
        public bool Pending => waiting || reconnecting;
        public bool LocalPractice => localSession;
        public bool IsAuthority => localSession || RaceEnvironment.Dedicated;
        public bool CanPrepare => !RaceEnvironment.Dedicated && !leaving && room != null;
        public double ServerClock => Now + (localSession || RaceEnvironment.Dedicated ? 0 : offset);
        public static double Now => Time.realtimeSinceStartupAsDouble;
        public RaceMember LocalPlayer
        {
            get
            {
                if (room == null) return null;
                foreach (RaceMember player in room.players)
                    if (player.id == localId) return player;
                return null;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootServer()
        {
            if (RaceEnvironment.Dedicated) Current.StartDedicated();
        }

        public void Begin(string operation, string invitation = "")
        {
            if (Pending) return;
            invitation = (invitation ?? "").Trim().ToUpperInvariant();
            if (operation == "join" && (invitation.Length != 6 || invitation.Any(character => !Uri.IsHexDigit(character))))
            {
                feedback = "Enter the six-character room code.";
                return;
            }

            if (!RaceEnvironment.Production)
            {
                try
                {
                    UseSimulator();
                    leaving = false;
                    feedback = authority.Join(localId, RaceSave.DisplayName, RaceSave.Data.equipped, operation, invitation) ?? "";
                    if (room == null || room.phase == SessionPhase.Closed) room = authority.Room?.phase == SessionPhase.Closed ? null : room;
                }
                catch (IOException) { feedback = "The development profile could not be written."; }
                return;
            }

            leaving = false;
            pendingCommand = operation;
            pendingCode = invitation;
            feedback = "Contacting race server...";
            waiting = true;
            if (link == null) Connect();
            else if (authenticated) SendRequest();
        }

        private void UseSimulator()
        {
            if (localSession) return;
            localSession = true;
            string root = Application.persistentDataPath;
            store = RaceRepositories.Competition(Path.Combine(root, "ranking-development.json"));
            string credential = Path.Combine(root, "session-development.key");
            string current = File.Exists(credential) ? File.ReadAllText(credential).Trim() : "";
            var account = store.Authenticate(current, RaceSave.DisplayName, out string issued);
            if (account == null)
                account = store.Authenticate("", RaceSave.DisplayName, out issued);
            if (account == null) throw new IOException("Development account unavailable.");
            if (issued.Length > 0) File.WriteAllText(credential, issued);
            localId = account.id;
            CreateAuthority();
        }

        private void CreateAuthority() => authority = NewAuthority();

        private RaceAuthority NewAuthority()
        {
            double maximum = ReadDuration("RACE_BALL_RACE_LIMIT", 300, 90, 600);
            double grace = ReadDuration("RACE_BALL_FINISH_GRACE", 75, 15, 180);
            double ballot = ReadDuration("RACE_BALL_VOTE_SECONDS", 25, 8, 90);
            RaceAuthority session = null;
            session = new RaceAuthority(() => Now, maximum, grace, ballot, () => session == authority);
            session.Changed += () => Broadcast(session);
            session.LoadHeat += track => { if (RaceEnvironment.Dedicated) StartDedicatedTrack(track); };
            session.ValidateResult += SaveResults;
            return session;
        }

        private RaceAuthority FindSession(string driverId)
        {
            bool HasDriver(RaceAuthority session) => session?.Room is { phase: not SessionPhase.Closed } current
                && current.players.Any(driver => driver.id == driverId);
            return HasDriver(authority) ? authority : rankedLobbies.FirstOrDefault(HasDriver);
        }

        private RaceAuthority FindRankedLobby()
        {
            if (authority.OpenRankedLobby) return authority;
            RaceAuthority waitingRoom = rankedLobbies.FirstOrDefault(lobby => lobby.OpenRankedLobby);
            if (waitingRoom != null) return waitingRoom;
            if ((authority.Room == null || authority.Room.phase == SessionPhase.Closed) && rankedLobbies.Count == 0)
                return authority;
            waitingRoom = NewAuthority();
            rankedLobbies.Add(waitingRoom);
            return waitingRoom;
        }

        private void StartWaitingLobby()
        {
            rankedLobbies.RemoveAll(lobby => lobby.Room == null || lobby.Room.phase == SessionPhase.Closed);
            if (authority.Room is { phase: not SessionPhase.Closed }) return;
            RaceAuthority next = rankedLobbies.FirstOrDefault(lobby => lobby.ReadyRankedLobby);
            if (next == null) return;
            rankedLobbies.Remove(next);
            runtime = null;
            authority = next;
            authority.TryStartRanked();
        }

        private static double ReadDuration(string setting, double fallback, double minimum, double maximum)
        {
            return double.TryParse(RaceEnvironment.Read(setting), out double value) && !double.IsNaN(value)
                ? Math.Clamp(value, minimum, maximum) : fallback;
        }

        private void StartDedicated()
        {
            try
            {
                string path = RaceEnvironment.Read("RACE_BALL_CERTIFICATE");
                string root = RaceEnvironment.Read("RACE_BALL_SERVER_DATA");
                if (path.Length == 0 || root.Length == 0) throw new IOException("Set RACE_BALL_CERTIFICATE and RACE_BALL_SERVER_DATA.");
                certificate = new X509Certificate2(path, RaceEnvironment.Read("RACE_BALL_CERTIFICATE_PASSWORD"));
                if (!certificate.HasPrivateKey) throw new IOException("The server certificate needs a private key.");
                string bind = RaceEnvironment.Read("RACE_BALL_BIND");
                if (!IPAddress.TryParse(bind.Length == 0 ? "127.0.0.1" : bind, out IPAddress address))
                    throw new IOException("RACE_BALL_BIND is not a valid IP.");
                int port = int.TryParse(RaceEnvironment.Read("RACE_BALL_PORT"), out int parsed) ? parsed : 27777;
                if (port is < 1 or > 65535) throw new IOException("Invalid port.");
                store = RaceRepositories.Competition(Path.Combine(Path.GetFullPath(root), "raceball-authority.json"), dedicated: true);
                listener = new TcpListener(address, port);
                listener.Start(24);
                Application.runInBackground = true;
                Application.targetFrameRate = 60;
                CreateAuthority();
                Debug.Log("RACE BALL AUTHORITY LISTENING on " + address + ":" + port);
            }
            catch (Exception error)
            {
                Debug.LogError("Race Ball server startup failed: " + error.Message);
                Application.Quit(1);
            }
        }

        private void StartDedicatedTrack(int track)
        {
            room = authority.Room;
            Time.timeScale = 1f;
            SceneManager.LoadSceneAsync(RaceCatalog.Current.tracks[track].scene, LoadSceneMode.Single);
        }

        private void Connect()
        {
            if (!RaceServerSettings.TryLoad(out endpoint, out string host, out endpointPort, out fingerprint))
            {
                waiting = reconnecting = false;
                feedback = "Race server unavailable. Try again later.";
                return;
            }

            try
            {
                using var digest = SHA256.Create();
                string suffix = BitConverter.ToString(digest.ComputeHash(Encoding.UTF8.GetBytes(endpoint + "/" + fingerprint))).Replace("-", "");
                tokenFile = Path.Combine(Application.persistentDataPath, "raceball-" + suffix.Substring(0, 24) + ".key");
                string token = File.Exists(tokenFile) ? File.ReadAllText(tokenFile).Trim() : "";
                link = new TlsSessionLink(host, endpointPort, fingerprint);
                link.Received += Receive;
                link.Closed += ConnectionLost;
                authenticated = false;
                lastPing = Now;
                link.Send(new SessionMessage { type = "hello", name = RaceSave.DisplayName, token = token, requestClock = Now });
            }
            catch (Exception)
            {
                waiting = reconnecting = false;
                feedback = "The race server could not be reached.";
            }
        }

        private void SendRequest()
        {
            if (pendingCommand == null) return;
            link?.Send(new SessionMessage
            { type = pendingCommand, code = pendingCode, name = RaceSave.DisplayName, value = RaceSave.Data.equipped });
        }

        public void Command(string type, int value = 0, bool ready = false)
        {
            if (room == null || leaving) return;
            var message = new SessionMessage { type = type, value = value, ready = ready, id = type == "vote" ? room.id : room.RaceId };
            if (localSession) feedback = authority.Command(localId, message) ?? "";
            else link?.Send(message);
        }

        public void SendDrive(Vector2 direction, bool jump)
        {
            if (room == null) return;
            double now = Now;
            if (!jump && now - lastSend < .045) return;
            lastSend = now;
            var packet = new SessionMessage { type = "drive", id = room.RaceId, value = room.heat, x = direction.x, z = direction.y,
                sequence = ++inputSequence, jump = jump };
            if (localSession)
            {
                if (simulatedLoss > 0 && packet.sequence % 100 < simulatedLoss) return;
                if (simulatedLatency > 0) StartCoroutine(Delayed(packet, simulatedLatency));
                else authority.Command(localId, packet);
            }
            else link?.Send(packet);
        }

        private System.Collections.IEnumerator Delayed(SessionMessage input, double delay)
        {
            RaceRoom expected = room;
            yield return new WaitForSecondsRealtime((float)delay);
            if (room == expected) authority.Command(localId, input);
        }

        public void PracticeBot() { if (localSession) authority.AddBot(localId); }
        public void PracticeRemove(int slot, bool intentional = true)
        {
            if (!localSession) return;
            var bot = Room?.players.FirstOrDefault(player => player.bot && player.slot == slot);
            if (bot != null) authority.Remove(bot.id, intentional);
        }
        public void PracticeReconnect(int slot)
        {
            if (!localSession) return;
            var bot = Room?.players.FirstOrDefault(player => player.bot && player.slot == slot);
            if (bot != null) authority.Join(bot.id, bot.name, bot.skin, "reconnect", "");
        }
        public void PracticeChange(int slot, bool ready, bool cycle = false) { if (localSession) authority.ChangeBot(slot, ready, cycle); }
        public void PracticeConditions(int latencyMilliseconds, int loss)
        {
            if (!localSession) return;
            simulatedLatency = Math.Clamp(latencyMilliseconds, 0, 500) * .001;
            simulatedLoss = Math.Clamp(loss, 0, 30);
        }

        public void BoardRequest()
        {
            if (!RaceEnvironment.Production)
            {
                try { UseSimulator(); board = store.Board(); }
                catch (IOException) { feedback = "Local standings could not be opened."; }
            }
            else if (link == null) Begin("board");
            else if (authenticated) link.Send(new SessionMessage { type = "board" });
        }

        public void Leave(bool goMenu = false)
        {
            bool resetPractice = localSession && room != null && !leaving;
            if (!localSession && !leaving && (room != null || (waiting && authenticated && pendingCommand != "board")))
                link?.Send(new SessionMessage { type = "leave" });
            pendingCommand = null;
            leaving = true;
            waiting = reconnecting = false;
            room = null;
            sessionTarget = null;
            requestedScene = null;
            runtime = null;
            if (resetPractice) authority.Reset();
            if (goMenu && SceneManager.GetActiveScene().name != "MainMenu")
                SceneTransitionManager.Navigate("MainMenu");
        }

        private void Receive(SessionMessage message)
        {
            if (message.version != SessionMessage.Current) { ConnectionLost("Incompatible game version."); return; }
            switch (message.type)
            {
                case "welcome":
                    try
                    {
                        if (!string.IsNullOrEmpty(message.token)) File.WriteAllText(tokenFile, message.token);
                    }
                    catch (IOException) { ConnectionLost("Unable to store the server identity."); return; }
                    localId = message.id;
                    authenticated = true;
                    bestPing = 10d;
                    SampleClock(message);
                    SendRequest();
                    break;
                case "pong": SampleClock(message); break;
                case "reconnect":
                    pendingCommand = "reconnect";
                    SendRequest();
                    break;
                case "room":
                {
                    bool recovered = reconnecting;
                    waiting = reconnecting = false;
                    if (leaving) return;
                    feedback = "";
                    SetRoom(message.room, message.obstacles);
                    if (recovered && room?.phase == SessionPhase.Loading && runtime != null)
                        Command("loaded", room.heat);
                    break;
                }
                case "error":
                    if (reconnecting) Leave(true);
                    waiting = reconnecting = false;
                    feedback = message.error;
                    break;
                case "board":
                    waiting = false;
                    board = message.board ?? Array.Empty<RankingRow>();
                    feedback = "";
                    break;
                case "credit":
                    RaceSave.ApplyAuthorityProgress(message.online, message.ranked, message.wins);
                    break;
            }
        }

        private void SampleClock(SessionMessage message)
        {
            double transit = Now - message.requestClock;
            if (transit < 0 || transit > bestPing + .08) return;
            bestPing = Math.Min(bestPing, transit);
            offset = message.clock + transit / 2 - Now;
        }

        private void ConnectionLost(string message)
        {
            ISessionLink ended = link;
            link = null;
            authenticated = false;
            ended?.Dispose();
            waiting = false;
            if (room != null && room.phase != SessionPhase.Closed && !leaving && !closing)
            {
                if (!reconnecting) retryUntil = Now + 11;
                reconnecting = true;
                retryAt = Now + 1;
                feedback = "Connection lost. Reconnecting...";
                return;
            }

            feedback = message;
        }

        private void SetRoom(RaceRoom snapshot, TransformSample[] obstacles = null)
        {
            if (snapshot == null) return;
            room = snapshot;
            leaving = false;
            if (runtime != null && obstacles != null) runtime.ApplySnapshot(obstacles);
            if (snapshot.phase == SessionPhase.Closed)
            {
                bool competitive = snapshot.ReturnToCompetitiveLobby;
                feedback = competitive ? "" : "The room has closed.";
                if (competitive) FrontEnd.OnlineActivityOnEntry = "ranked-wait";
                room = null;
                runtime = null;
                sessionTarget = null;
                leaving = true;
                requestedScene = SceneManager.GetActiveScene().name == "MainMenu" && !SceneTransitionManager.Busy
                    ? null : "MainMenu";
                return;
            }

            if (snapshot.phase == SessionPhase.Lobby)
            {
                if (sessionTarget != null)
                {
                    sessionTarget = null;
                    runtime = null;
                    FrontEnd.OnlineLobbyOnEntry = true;
                    requestedScene = "MainMenu";
                }
                return;
            }

            if (snapshot.ranked && (snapshot.phase is SessionPhase.Awards or SessionPhase.Vote))
            {
                string ceremony = snapshot.id + "/awards";
                if (sessionTarget == ceremony) return;
                sessionTarget = ceremony;
                runtime = null;
                requestedScene = "AwardsCeremony";
                return;
            }

            if (snapshot.phase is SessionPhase.Loading or SessionPhase.Racing)
            {
                if (sessionTarget == snapshot.RaceId) return;
                sessionTarget = snapshot.RaceId;
                requestedScene = RaceCatalog.Current.tracks[snapshot.track].scene;
                inputSequence = 0;
                runtime = null;
            }
        }

        private void Broadcast(RaceAuthority session)
        {
            RaceRoom snapshot = session.Room;
            if (localSession)
            {
                if (!leaving) SetRoom(snapshot);
                return;
            }
            if (snapshot == null) return;
            bool active = session == authority;
            if (active) room = snapshot;
            TransformSample[] movers = active && snapshot.phase == SessionPhase.Racing ? runtime?.ObstacleSnapshot() : null;
            foreach (var peer in peers)
                if (peer.id != null && snapshot.players.Any(p => p.id == peer.id))
                    peer.link.Send(new SessionMessage { type = "room", room = snapshot, obstacles = movers });
        }

        private void SaveResults(RaceRoom session)
        {
            try
            {
                var previousWins = session.ranked
                    ? session.players.ToDictionary(player => player.id, player => store.Find(player.id)?.wins ?? 0)
                    : null;
                store.Commit(OfficialResult.Capture(session), localSession);
                if (previousWins != null)
                {
                    foreach (var player in session.players)
                    {
                        int wins = store.Find(player.id)?.wins ?? 0;
                        if (wins > previousWins[player.id] && wins is 1 or 3) player.unlockedReward = wins == 1 ? 7 : 8;
                    }
                }
                if (localSession)
                {
                    var own = store.Find(localId);
                    RaceSave.ApplyAuthorityProgress(own.online, own.completed, own.wins);
                }
                else foreach (Peer peer in peers) SendCredits(peer);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogError("Race Ball could not commit the authoritative result.");
                foreach (Peer peer in peers) peer.link.Send(new SessionMessage { type = "error", error = "The result could not be saved." });
            }
        }

        private void SendCredits(Peer peer)
        {
            RankingRow row = peer.id != null ? store.Find(peer.id) : null;
            if (row != null)
                peer.link.Send(new SessionMessage { type = "credit", online = row.online, ranked = row.completed, wins = row.wins });
        }

        private void Accept()
        {
            for (int i = 0; i < 4 && listener.Pending(); i++)
            {
                TcpClient socket = listener.AcceptTcpClient();
                if (peers.Count >= 24) { socket.Dispose(); continue; }
                var peer = new Peer { link = new TlsSessionLink(socket, certificate), joined = Now };
                peers.Add(peer);
                peer.link.Received += message => ServerReceive(peer, message);
            }
        }

        private void ServerReceive(Peer peer, SessionMessage message)
        {
            if (message.version != SessionMessage.Current)
            {
                peer.link.Send(new SessionMessage { type = "error", error = "Incompatible game version." });
                return;
            }
            if (Now - peer.rateStart > 1) { peer.rateStart = Now; peer.rate = 0; }
            if (++peer.rate > 100) { peer.link.Dispose(); return; }

            if (message.type == "hello" && peer.account == null)
            {
                try
                {
                    var account = store.Authenticate(message.token, SafeName(message.name), out string issued);
                    if (account == null || peers.Any(x => x != peer && !x.link.Dead && x.id == account.id))
                    { peer.link.Send(new SessionMessage { type = "error", error = "The server identity is invalid or already connected." }); return; }
                    peer.account = account;
                    peer.id = account.id;
                    peer.link.Send(new SessionMessage { type = "welcome", id = peer.id, token = issued, clock = Now, requestClock = message.requestClock });
                    SendCredits(peer);
                }
                catch (IOException) { peer.link.Send(new SessionMessage { type = "error", error = "Server identity service is unavailable." }); }
                return;
            }
            if (peer.account == null) return;
            if (message.type == "ping")
            {
                peer.link.Send(new SessionMessage { type = "pong", clock = Now, requestClock = message.requestClock });
                return;
            }
            if (message.type == "board") { peer.link.Send(new SessionMessage { type = "board", board = store.Board() }); return; }

            RaceAuthority session = FindSession(peer.id);
            string error;
            if (message.type is "create" or "join" or "queue" or "reconnect")
            {
                int skin = Mathf.Clamp(message.value, 0, 8);
                RankingRow record = store.Find(peer.id);
                if ((skin == 5 && record.online == 0) || (skin == 6 && record.completed == 0) || (skin == 7 && record.wins == 0)
                    || (skin == 8 && record.wins < 3)) skin = 0;
                session ??= message.type == "queue" ? FindRankedLobby() : authority;
                error = session.Join(peer.id, SafeName(message.name), skin, message.type, message.code ?? "");
            }
            else error = session != null ? session.Command(peer.id, message)
                : message.type == "leave" ? null : "A room is required.";
            if (error != null) peer.link.Send(new SessionMessage { type = "error", error = error });
        }

        private static string SafeName(string name)
        {
            var clean = new string((name ?? "").Where(c => char.IsLetterOrDigit(c) || c is ' ' or '_' or '-' or '.').Take(20).ToArray()).Trim();
            return clean.Length == 0 ? "Driver" : clean;
        }

        public void TrackReady(NetworkTrack active)
        {
            runtime = active;
            if (IsAuthority) authority.AuthorityLoaded();
            if (!RaceEnvironment.Dedicated) Command("loaded", Room.heat);
        }

        internal RaceAuthority GetAuthority() => authority;

        private void Update()
        {
            if (listener != null)
            {
                Accept();
                for (int i = peers.Count - 1; i >= 0; i--)
                {
                    var peer = peers[i];
                    peer.link.Pump();
                    if (!peer.link.Dead && (peer.account != null || Now - peer.joined < 13d)) continue;
                    peer.link.Dispose();
                    peers.RemoveAt(i);
                    if (peer.id != null && !peers.Any(x => x.id == peer.id)) FindSession(peer.id)?.Remove(peer.id, false);
                }
            }
            else link?.Pump();

            if (link != null && Now - lastPing > 2)
            {
                lastPing = Now;
                link.Send(new SessionMessage { type = "ping", requestClock = Now });
            }
            if (reconnecting && link == null && Now >= retryAt)
            {
                if (Now >= retryUntil) { feedback = "The reconnection window has expired."; Leave(true); }
                else { pendingCommand = "reconnect"; Connect(); }
            }

            authority?.Tick();
            if (listener != null) StartWaitingLobby();
            if (listener != null && room?.phase == SessionPhase.Racing && Now - simBroadcast > .066)
            {
                simBroadcast = Now;
                Broadcast(authority);
            }

            if (requestedScene != null && !SceneTransitionManager.Busy && SceneTransitionManager.Navigate(requestedScene))
                requestedScene = null;
        }

        private void OnDestroy()
        {
            closing = true;
            listener?.Stop();
            foreach (Peer peer in peers) peer.link.Dispose();
            link?.Dispose();
            certificate?.Dispose();
        }
    }
}
