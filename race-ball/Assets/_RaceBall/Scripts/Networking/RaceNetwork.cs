using System.IO;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace RaceBall.StageThree
{
    /// <summary>
    /// Builds the Netcode for GameObjects stack used by the dedicated server and by every online client:
    /// a <see cref="NetworkManager"/> with Unity Transport (UDP, DTLS encryption) and the session channel prefab.
    /// Scene management stays off on purpose: one server hosts the active race while other connected players are
    /// still in menus or in a waiting room, so each client loads its own scenes from the room state.
    /// </summary>
    internal static class RaceNetwork
    {
        private const string ChannelResource = "RaceBallSessionChannel";
        private static GameObject channelPrefab;

        public static GameObject ChannelPrefab
        {
            get
            {
                if (channelPrefab == null) channelPrefab = Resources.Load<GameObject>(ChannelResource);
                if (channelPrefab == null) throw new IOException("The Netcode session channel prefab is missing from Resources.");
                return channelPrefab;
            }
        }

        public static NetworkManager Create()
        {
            var root = new GameObject("Race Ball Network");
            root.SetActive(false);
            var transport = root.AddComponent<UnityTransport>();
            transport.UseEncryption = true;
            transport.ConnectTimeoutMS = 1000;
            transport.MaxConnectAttempts = 7;
            transport.HeartbeatTimeoutMS = 500;
            transport.DisconnectTimeoutMS = 10000;
            transport.MaxPayloadSize = 16 * 1024;

            var manager = root.AddComponent<NetworkManager>();
            manager.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                ProtocolVersion = SessionProtocol.Version,
                ConnectionApproval = true,
                EnableSceneManagement = false,
                TickRate = 30,
                ClientConnectionBufferTimeout = 10,
                ForceSamePrefabs = true,
            };
            root.SetActive(true);
            manager.AddNetworkPrefab(ChannelPrefab);
            return manager;
        }

        public static UnityTransport Transport(NetworkManager manager) => (UnityTransport)manager.NetworkConfig.NetworkTransport;
    }
}
