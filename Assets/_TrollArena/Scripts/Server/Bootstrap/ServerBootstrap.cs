using TrollArena.Server.Connection;
using TrollArena.Server.Item;
using TrollArena.Server.Result;
using TrollArena.Server.Room;
using TrollArena.Server.Session;
using TrollArena.Shared.Combat;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Result;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Bootstrap
{
    public class ServerBootstrap : MonoBehaviour
    {
        [SerializeField] private ConnectionApprovalHandler connectionApprovalHandler;

        [SerializeField] private PlayerSessionManager playerSessionManager;

        [SerializeField] private RoomNetworkBridge roomNetworkBridgePrefab;

        [SerializeField] private RoomRequestHandler roomRequestHandler;
        [SerializeField] private ClientSessionSpawner clientSessionSpawner;
        [SerializeField] private NetworkObject giftNetworkBridgePrefab;
        [SerializeField] private NetworkObject matchResultBridgePrefab;
        [SerializeField] private MatchResultNetworkHandler matchResultNetworkHandler;
        private NetworkObject combatVfxNetworkInstance;
        [SerializeField] private NetworkObject combatVfxNetworkPrefab;
        private NetworkObject giftNetworkBridgeInstance;
        private NetworkObject matchResultNetworkBridgeInstance;
        [Header("Player Spawn")]
        [SerializeField] private PlayerSpawnSystem playerSpawnSystem;
        private void Start()
        {
#if UNITY_SERVER || UNITY_EDITOR
            StartDedicatedServer();
#endif
        }

        private void StartDedicatedServer()
        {
            NetworkManager networkManager = NetworkManager.Singleton;
            if (networkManager == null)
            {
                Debug.LogError(
                    "[SERVER] NetworkManager.Singleton was not found."
                );

                return;
            }

            if (connectionApprovalHandler == null)
            {
                Debug.LogError(
                    "[SERVER] ConnectionApprovalHandler not assigned."
                );

                return;
            }
            networkManager.NetworkConfig.ConnectionApproval = true;

            connectionApprovalHandler.Initialize(networkManager);
            playerSessionManager.Initialize(networkManager);
            clientSessionSpawner.Initialize(networkManager);
            bool started = NetworkManager.Singleton.StartServer();

            if (!started)
            {

                return;
            }
            RoomNetworkBridge roomNetworkBridge = Instantiate(roomNetworkBridgePrefab);
            NetworkObject networkObject = roomNetworkBridge.GetComponent<NetworkObject>();
            networkObject.Spawn();
            giftNetworkBridgeInstance = Instantiate(giftNetworkBridgePrefab);
            giftNetworkBridgeInstance.Spawn();
            GiftNetworkBridge runtimeGiftBridge = giftNetworkBridgeInstance.GetComponent<GiftNetworkBridge>();

            if (runtimeGiftBridge == null)
            {
                Debug.LogError("[SERVER] GiftNetworkBridge component missing");
                return;
            }

            if (playerSpawnSystem == null)
            {
                Debug.LogError("[SERVER] PlayerSpawnSystem not assigned");
                return;
            }

            playerSpawnSystem.SetGiftNetworkBridge(runtimeGiftBridge);
            matchResultNetworkBridgeInstance = Instantiate(matchResultBridgePrefab);
            matchResultNetworkBridgeInstance.Spawn();
            MatchResultNetworkBridge runtimeBridge = matchResultNetworkBridgeInstance.GetComponent<MatchResultNetworkBridge>();
            matchResultNetworkHandler.SetNetworkBridge(runtimeBridge);
            roomRequestHandler.SetRoomNetworkBridge(roomNetworkBridge);
            combatVfxNetworkInstance = Instantiate(combatVfxNetworkPrefab);
            combatVfxNetworkInstance.Spawn();
        }
    }
}