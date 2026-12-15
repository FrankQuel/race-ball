using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using RaceBall.Gameplay;
using RaceBall.StageTwo;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RaceBall.StageThree
{
    /// <summary>
    /// Online session of Race Ball. In production the dedicated server runs the <see cref="RaceAuthority"/> and
    /// players talk to it through Netcode for GameObjects (<see cref="RaceSessionChannel"/> RPCs over Unity Transport
    /// with DTLS). In development everything runs locally with practice bots, without any network.
    /// </summary>
    public sealed class OnlineGame : MonoBehaviour
    {
        private sealed class Peer
        {
            public ulong client;
            public string id, issued;
            public double rateStart;
            public int rate;
        }

        private const double MotionInterval = .05;
        private const int MaximumPeers = 24;
        private static OnlineGame instance;
        private readonly Dictionary<ulong, Peer> peers = new();
        private readonly List<ulong> evicted = new();
        private readonly List<RaceAuthority> rankedLobbies = new();
        private RaceAuthority authority;
        private ICompetitiveRepository store;
        private NetworkManager network;
        private ServerTarget target;
        private Task<IPAddress[]> lookup;
        private IPAddress pendingAddress;
        private string pendingCommand, pendingCode, tokenFile, localId, sessionTarget, requestedScene, autopilotName;
        private int inputSequence, motionSequence, lastMotion = -1;
        private double lastSend, motionBroadcast, offset, epoch, retryAt, retryUntil, connectDeadline, autopilotIdle;
        private double simulatedLatency;
        private int simulatedLoss;
        private bool localSession, waiting, leaving, reconnecting, authenticated, closing, linkOpen, server, autopilot, autopilotQueued;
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
        /// <summary>Test driver (RACE_BALL_AUTOPILOT=queue): joins Global Ranking and steers along the route by itself.</summary>
        public bool Autopilot => autopilot;
        /// <summary>Unreliable motion frames applied by this client (diagnostics of the autopilot test).</summary>
        internal int MotionFrames { get; private set; }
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

        private string DisplayName => autopilotName ?? RaceSave.DisplayName;
        private bool ClientConnected => network != null && network.IsConnectedClient && !network.ShutdownInProgress;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootServer()
        {
            if (RaceEnvironment.Dedicated) Current.StartDedicated();
            else if (RaceEnvironment.Production && !Application.isEditor && RaceEnvironment.Read("RACE_BALL_AUTOPILOT") == "queue")
            {
                OnlineGame game = Current;
                game.autopilot = true;
                string tag = RaceEnvironment.Read("RACE_BALL_IDENTITY");
                game.autopilotName = "Probe " + (tag.Length > 0 ? tag : "1");
                game.autopilotIdle = Now + 120;
                Application.targetFrameRate = 60;
                Debug.Log("RACE BALL AUTOPILOT READY as " + game.autopilotName);
            }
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
            if (!linkOpen) Connect();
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

        // =========================================================================================================
        // Dedicated server
        // =========================================================================================================

        private void StartDedicated()
        {
            try
            {
                string path = RaceEnvironment.Read("RACE_BALL_CERTIFICATE");
                string root = RaceEnvironment.Read("RACE_BALL_SERVER_DATA");
                if (path.Length == 0 || root.Length == 0) throw new IOException("Set RACE_BALL_CERTIFICATE and RACE_BALL_SERVER_DATA.");
                ServerCertificate.Load(path, RaceEnvironment.Read("RACE_BALL_CERTIFICATE_PASSWORD"),
                    out string certificatePem, out string privateKeyPem, out string fingerprint);
                string bind = RaceEnvironment.Read("RACE_BALL_BIND");
                if (!IPAddress.TryParse(bind.Length == 0 ? "127.0.0.1" : bind, out IPAddress address))
                    throw new IOException("RACE_BALL_BIND is not a valid IP.");
                if (!ushort.TryParse(RaceEnvironment.Read("RACE_BALL_PORT"), out ushort port)) port = 27777;
                if (port == 0) throw new IOException("Invalid port.");
                store = RaceRepositories.Competition(Path.Combine(Path.GetFullPath(root), "raceball-authority.json"), dedicated: true);

                network = RaceNetwork.Create();
                var transport = RaceNetwork.Transport(network);
                transport.SetConnectionData(true, address.ToString(), port, address.ToString());
                transport.SetServerSecrets(certificatePem, privateKeyPem);
                network.ConnectionApprovalCallback = Approve;
                network.OnClientConnectedCallback += ServerClientConnected;
                network.OnClientDisconnectCallback += ServerClientDisconnected;
                Application.runInBackground = true;
                Application.targetFrameRate = 60;
                if (!network.StartServer()) throw new IOException($"Unity Transport could not listen on {address}:{port} (UDP).");
                GameObject channel = Instantiate(RaceNetwork.ChannelPrefab);
                DontDestroyOnLoad(channel);
                channel.GetComponent<NetworkObject>().Spawn();
                server = true;
                CreateAuthority();
                Debug.Log($"RACE BALL AUTHORITY LISTENING on {address}:{port} (UDP + DTLS, Netcode for GameObjects, certificate {fingerprint})");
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

        private double Epoch => Now - network.ServerTime.Time;
        private static RaceSessionChannel Channel => RaceSessionChannel.Instance;

        /// <summary>Netcode connection approval: protocol version, identity token and one connection per player.</summary>
        private void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.CreatePlayerObject = false;
            response.Pending = false;
            response.Approved = false;
            if (!Wire.TryReadHello(request.Payload, out ushort version, out string name, out string token))
            { response.Reason = "Invalid connection request."; return; }
            if (version != SessionProtocol.Version) { response.Reason = "Incompatible game version."; return; }
            if (peers.Count >= MaximumPeers) { response.Reason = "The race server is full. Try again later."; return; }

            RankingRow account;
            string issued;
            try { account = store.Authenticate(token, SafeName(name), out issued); }
            catch (IOException) { response.Reason = "Server identity service is unavailable."; return; }
            if (account == null) { response.Reason = "The server identity is invalid."; return; }

            // A valid token proves the identity, so a new connection replaces a stale one (for example after a network drop).
            foreach (Peer previous in peers.Values.Where(peer => peer.id == account.id).ToArray())
            {
                peers.Remove(previous.client);
                evicted.Add(previous.client);
            }
            peers[request.ClientNetworkId] = new Peer { client = request.ClientNetworkId, id = account.id, issued = issued };
            response.Approved = true;
        }

        private void ServerClientConnected(ulong client)
        {
            if (!peers.TryGetValue(client, out Peer peer) || Channel == null) return;
            Channel.GreetingRpc(new SessionGreeting { id = peer.id, token = peer.issued, epoch = Epoch }, To(client));
            peer.issued = null;
            SendCredits(peer);
        }

        private void ServerClientDisconnected(ulong client)
        {
            if (!peers.Remove(client, out Peer peer)) return;
            if (!peers.Values.Any(other => other.id == peer.id)) FindSession(peer.id)?.Remove(peer.id, false);
        }

        private RpcParams To(ulong client) => Channel.RpcTarget.Single(client, RpcTargetUse.Temp);

        private List<ulong> Members(RaceRoom snapshot) =>
            peers.Values.Where(peer => snapshot.players.Any(player => player.id == peer.id)).Select(peer => peer.client).ToList();

        private bool Allow(Peer peer)
        {
            if (Now - peer.rateStart > 1) { peer.rateStart = Now; peer.rate = 0; }
            if (++peer.rate <= 100) return true;
            if (!evicted.Contains(peer.client)) evicted.Add(peer.client);
            return false;
        }

        internal void ServerRequest(ulong client, SessionMessage message)
        {
            if (!server || message == null || !peers.TryGetValue(client, out Peer peer) || !Allow(peer)) return;
            if (message.type == "board") { Channel.BoardRpc(new RankingBoard { rows = store.Board() }, To(client)); return; }

            RaceAuthority session = FindSession(peer.id);
            string error;
            if (message.type is "create" or "join" or "queue" or "reconnect")
            {
                int skin = Mathf.Clamp(message.value, 0, 8);
                RankingRow record = store.Find(peer.id);
                if (record == null || (skin == 5 && record.online == 0) || (skin == 6 && record.completed == 0)
                    || (skin == 7 && record.wins == 0) || (skin == 8 && record.wins < 3)) skin = 0;
                session ??= message.type == "queue" ? FindRankedLobby() : authority;
                error = session.Join(peer.id, SafeName(message.name), skin, message.type, message.code ?? "");
            }
            else if (message.type == "drive") error = null;
            else error = session != null ? session.Command(peer.id, message)
                : message.type == "leave" ? null : "A room is required.";
            if (error != null) SendError(client, error);
        }

        internal void ServerDrive(ulong client, SessionMessage message)
        {
            if (!server || message?.type != "drive" || !peers.TryGetValue(client, out Peer peer) || !Allow(peer)) return;
            FindSession(peer.id)?.Command(peer.id, message);
        }

        private void SendError(ulong client, string error) => Channel?.ErrorRpc(new SessionText { text = error }, To(client));

        private static string SafeName(string name)
        {
            var clean = new string((name ?? "").Where(c => char.IsLetterOrDigit(c) || c is ' ' or '_' or '-' or '.').Take(20).ToArray()).Trim();
            return clean.Length == 0 ? "Driver" : clean;
        }

        private void Broadcast(RaceAuthority session)
        {
            RaceRoom snapshot = session.Room;
            if (localSession)
            {
                if (!leaving) SetRoom(snapshot);
                return;
            }
            if (snapshot == null || !server || Channel == null) return;
            if (session == authority) room = snapshot;
            List<ulong> members = Members(snapshot);
            if (members.Count > 0) Channel.RoomRpc(new RoomUpdate { room = snapshot, epoch = Epoch }, Channel.RpcTarget.Group(members, RpcTargetUse.Temp));
        }

        private void BroadcastMotion()
        {
            RaceRoom snapshot = authority.Room;
            List<ulong> members = Members(snapshot);
            if (members.Count == 0 || Channel == null) return;
            var frame = new MotionFrame
            {
                raceId = snapshot.RaceId,
                sequence = ++motionSequence,
                epoch = Epoch,
                players = snapshot.players.Select((player, index) => new MotionSample
                {
                    index = index, checkpoint = player.checkpoint, respawnSequence = player.respawnSequence,
                    segment = player.segment, position = player.position, rotation = player.rotation
                }).ToArray(),
                obstacles = runtime?.ObstacleSnapshot() ?? Array.Empty<TransformSample>(),
            };
            Channel.MotionRpc(frame, Channel.RpcTarget.Group(members, RpcTargetUse.Temp));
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
                else foreach (Peer peer in peers.Values) SendCredits(peer);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogError("Race Ball could not commit the authoritative result.");
                if (!localSession) foreach (Peer peer in peers.Values) SendError(peer.client, "The result could not be saved.");
            }
        }

        private void SendCredits(Peer peer)
        {
            RankingRow row = peer.id != null ? store.Find(peer.id) : null;
            if (row != null && Channel != null) Channel.CreditRpc(row.online, row.completed, row.wins, To(peer.client));
        }

        // =========================================================================================================
        // Client
        // =========================================================================================================

        private void Connect()
        {
            if (!RaceServerSettings.TryLoad(out target))
            {
                waiting = reconnecting = false;
                feedback = "Race server unavailable. Try again later.";
                return;
            }

            try
            {
                using var digest = SHA256.Create();
                string identity = RaceEnvironment.Read("RACE_BALL_IDENTITY");
                string suffix = BitConverter.ToString(digest.ComputeHash(Encoding.UTF8.GetBytes(target.Endpoint + "/" + target.Fingerprint
                    + (identity.Length > 0 ? "/" + identity : "")))).Replace("-", "");
                tokenFile = Path.Combine(Application.persistentDataPath, "raceball-" + suffix.Substring(0, 24) + ".key");
            }
            catch (Exception)
            {
                waiting = reconnecting = false;
                feedback = "The race server could not be reached.";
                return;
            }

            linkOpen = true;
            authenticated = false;
            connectDeadline = Now + 15;
            pendingAddress = null;
            if (IPAddress.TryParse(target.Host, out IPAddress address)) pendingAddress = address;
            else lookup = Dns.GetHostAddressesAsync(target.Host);
        }

        private void ResolveAndStart()
        {
            if (lookup != null && lookup.IsCompleted)
            {
                Task<IPAddress[]> finished = lookup;
                lookup = null;
                IPAddress[] found = finished.Status == TaskStatus.RanToCompletion ? finished.Result : Array.Empty<IPAddress>();
                pendingAddress = found.FirstOrDefault(ip => ip.AddressFamily == AddressFamily.InterNetwork) ?? found.FirstOrDefault();
                if (pendingAddress == null) { ConnectionLost("The race server could not be reached."); return; }
            }
            if (pendingAddress == null) return;
            if (network == null)
            {
                network = RaceNetwork.Create();
                network.OnClientDisconnectCallback += _ => { if (!server) ClientDisconnected(); };
                network.OnTransportFailure += () => { if (!server) ClientDisconnected(); };
            }
            if (network.IsListening || network.ShutdownInProgress) return;

            IPAddress address = pendingAddress;
            pendingAddress = null;
            string token = "";
            try { if (File.Exists(tokenFile)) token = File.ReadAllText(tokenFile).Trim(); }
            catch (IOException) { }
            var transport = RaceNetwork.Transport(network);
            transport.SetConnectionData(true, address.ToString(), target.Port);
            transport.SetClientSecrets(target.ServerName, target.CertificatePem);
            network.NetworkConfig.ConnectionData = Wire.Hello(DisplayName, token);
            if (!network.StartClient()) ConnectionLost("The race server could not be reached.");
        }

        private void ClientDisconnected()
        {
            if (!linkOpen) return;
            string reason = network?.DisconnectReason;
            ConnectionLost(!string.IsNullOrEmpty(reason) ? reason
                : authenticated ? "The server connection was closed or unavailable." : "The race server could not be reached.");
        }

        private void SendRequest()
        {
            if (pendingCommand == null) return;
            Request(new SessionMessage { type = pendingCommand, code = pendingCode, name = DisplayName, value = RaceSave.Data.equipped });
        }

        private void Request(SessionMessage message)
        {
            if (authenticated && ClientConnected && Channel != null) Channel.RequestRpc(message);
        }

        public void Command(string type, int value = 0, bool ready = false)
        {
            if (room == null || leaving) return;
            var message = new SessionMessage { type = type, value = value, ready = ready, id = type == "vote" ? room.id : room.RaceId };
            if (localSession) feedback = authority.Command(localId, message) ?? "";
            else Request(message);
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
            else if (authenticated && ClientConnected && Channel != null)
            {
                if (jump) Channel.JumpRpc(packet);
                else Channel.DriveRpc(packet);
            }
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
            else if (!linkOpen) Begin("board");
            else if (authenticated) Request(new SessionMessage { type = "board" });
        }

        public void Leave(bool goMenu = false)
        {
            bool resetPractice = localSession && room != null && !leaving;
            if (!localSession && !leaving && (room != null || (waiting && authenticated && pendingCommand != "board")))
                Request(new SessionMessage { type = "leave" });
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

        internal void ClientGreeting(SessionGreeting greeting)
        {
            if (server || !linkOpen) return;
            try
            {
                if (!string.IsNullOrEmpty(greeting.token)) File.WriteAllText(tokenFile, greeting.token);
            }
            catch (IOException) { ConnectionLost("Unable to store the server identity."); return; }
            localId = greeting.id;
            epoch = greeting.epoch;
            lastMotion = -1;
            authenticated = true;
            SyncClock();
            if (autopilot) Debug.Log("RACE BALL AUTOPILOT CONNECTED as " + DisplayName + " (" + localId + ")");
            SendRequest();
        }

        internal void ClientRoom(RoomUpdate update)
        {
            if (server || !linkOpen) return;
            epoch = update.epoch;
            bool recovered = reconnecting;
            waiting = reconnecting = false;
            if (leaving) return;
            feedback = "";
            if (autopilot && (room == null || room.phase != update.room.phase || room.heat != update.room.heat))
                Debug.Log($"RACE BALL AUTOPILOT ROOM {update.room.phase} heat {update.room.heat + 1} track {update.room.track + 1} players {update.room.players.Length}");
            SetRoom(update.room);
            if (recovered && room?.phase == SessionPhase.Loading && runtime != null)
                Command("loaded", room.heat);
        }

        internal void ClientMotion(MotionFrame frame)
        {
            if (server || room == null || frame.raceId != room.RaceId || frame.sequence <= lastMotion) return;
            lastMotion = frame.sequence;
            MotionFrames++;
            epoch = frame.epoch;
            foreach (MotionSample sample in frame.players)
            {
                if (sample.index < 0 || sample.index >= room.players.Length) continue;
                RaceMember player = room.players[sample.index];
                player.position = sample.position;
                player.rotation = sample.rotation;
                player.segment = sample.segment;
                player.checkpoint = sample.checkpoint;
                player.respawnSequence = sample.respawnSequence;
            }
            runtime?.ApplySnapshot(frame.obstacles);
        }

        internal void ClientBoard(RankingBoard update)
        {
            if (server) return;
            waiting = false;
            board = update.rows ?? Array.Empty<RankingRow>();
            feedback = "";
        }

        internal void ClientError(string message)
        {
            if (server) return;
            if (reconnecting) Leave(true);
            waiting = reconnecting = false;
            feedback = message;
            if (autopilot) Debug.Log("RACE BALL AUTOPILOT ERROR " + message);
        }

        internal void ClientCredit(int online, int ranked, int wins)
        {
            if (!server) RaceSave.ApplyAuthorityProgress(online, ranked, wins);
        }

        private void SyncClock()
        {
            if (ClientConnected && authenticated) offset = network.ServerTime.Time + epoch - Now;
        }

        private void ConnectionLost(string message)
        {
            linkOpen = false;
            authenticated = false;
            lookup = null;
            pendingAddress = null;
            if (network != null && network.IsListening && !network.ShutdownInProgress) network.Shutdown();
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
            if (autopilot) Debug.Log("RACE BALL AUTOPILOT DISCONNECTED " + message);
        }

        private void SetRoom(RaceRoom snapshot)
        {
            if (snapshot == null) return;
            room = snapshot;
            leaving = false;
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
                if (autopilot) FinishAutopilot(snapshot);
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

        private void FinishAutopilot(RaceRoom closed)
        {
            string summary = string.Join(", ", closed.players.Select(player => player.name + " " + string.Join("/", player.times)));
            Debug.Log("RACE BALL AUTOPILOT DONE " + (closed.ReturnToCompetitiveLobby ? "tournament complete" : "room closed") + ": " + summary);
            Application.Quit(closed.ReturnToCompetitiveLobby ? 0 : 3);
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
            if (server)
            {
                foreach (ulong client in evicted)
                    if (network.ConnectedClientsIds.Contains(client)) network.DisconnectClient(client, "This player connected again from another game.");
                evicted.Clear();
            }
            else if (linkOpen)
            {
                ResolveAndStart();
                if (linkOpen && !authenticated && Now > connectDeadline) ConnectionLost("The race server could not be reached.");
                SyncClock();
            }

            if (reconnecting && !linkOpen && Now >= retryAt)
            {
                if (Now >= retryUntil) { feedback = "The reconnection window has expired."; Leave(true); }
                else { pendingCommand = "reconnect"; Connect(); }
            }

            if (autopilot) DriveAutopilot();

            authority?.Tick();
            if (server) StartWaitingLobby();
            if (server && room?.phase == SessionPhase.Racing && Now - motionBroadcast > MotionInterval)
            {
                motionBroadcast = Now;
                BroadcastMotion();
            }

            if (requestedScene != null && !SceneTransitionManager.Busy && SceneTransitionManager.Navigate(requestedScene))
                requestedScene = null;
        }

        private void DriveAutopilot()
        {
            if (!autopilotQueued && !Pending && room == null && Time.realtimeSinceStartup > 4f)
            {
                autopilotQueued = true;
                Begin("queue");
            }
            if (room != null) autopilotIdle = Now + 120;
            else if (Now > autopilotIdle)
            {
                Debug.Log("RACE BALL AUTOPILOT GAVE UP: " + feedback);
                Application.Quit(2);
            }
        }

        private void OnDestroy()
        {
            closing = true;
            if (network != null && network.IsListening) network.Shutdown();
        }
    }
}
