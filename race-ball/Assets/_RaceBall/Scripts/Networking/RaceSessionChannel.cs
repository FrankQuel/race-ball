using Unity.Netcode;

namespace RaceBall.StageThree
{
    /// <summary>
    /// The only networked object of Race Ball. The dedicated server spawns it once; every client receives it on
    /// connection and keeps it across scene changes. All session traffic travels through its RPCs:
    /// requests and inputs go to the server, room state, motion and results go to the members of each room.
    /// </summary>
    public sealed class RaceSessionChannel : NetworkBehaviour
    {
        public static RaceSessionChannel Instance { get; private set; }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            if (transform.parent == null) DontDestroyOnLoad(gameObject);
        }

        public override void OnNetworkDespawn()
        {
            if (Instance == this) Instance = null;
        }

        // ---- Client -> server -------------------------------------------------------------------------------

        [Rpc(SendTo.Server)]
        public void RequestRpc(SessionMessage request, RpcParams rpcParams = default) =>
            OnlineGame.Existing?.ServerRequest(rpcParams.Receive.SenderClientId, request);

        /// <summary>Steering samples: unreliable, a lost one is replaced by the next (sent about 22 times per second).</summary>
        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
        public void DriveRpc(SessionMessage drive, RpcParams rpcParams = default) =>
            OnlineGame.Existing?.ServerDrive(rpcParams.Receive.SenderClientId, drive);

        /// <summary>Jumps must not be lost, so they use the reliable channel.</summary>
        [Rpc(SendTo.Server)]
        public void JumpRpc(SessionMessage drive, RpcParams rpcParams = default) =>
            OnlineGame.Existing?.ServerDrive(rpcParams.Receive.SenderClientId, drive);

        // ---- Server -> clients (only the server may invoke them) ----------------------------------------------

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void GreetingRpc(SessionGreeting greeting, RpcParams rpcParams) => OnlineGame.Existing?.ClientGreeting(greeting);

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void RoomRpc(RoomUpdate update, RpcParams rpcParams) => OnlineGame.Existing?.ClientRoom(update);

        [Rpc(SendTo.SpecifiedInParams, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
        public void MotionRpc(MotionFrame frame, RpcParams rpcParams) => OnlineGame.Existing?.ClientMotion(frame);

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void BoardRpc(RankingBoard board, RpcParams rpcParams) => OnlineGame.Existing?.ClientBoard(board);

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void ErrorRpc(SessionText error, RpcParams rpcParams) => OnlineGame.Existing?.ClientError(error.text);

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void CreditRpc(int online, int ranked, int wins, RpcParams rpcParams) =>
            OnlineGame.Existing?.ClientCredit(online, ranked, wins);
    }
}
