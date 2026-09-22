using TrollArena.Server.Connection;
using TrollArena.Server.Room;
using TrollArena.Server.Session;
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
        private NetworkObject giftNetworkBridgeInstance;
        private void Start()
        {
#if UNITY_SERVER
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
                Debug.LogError(
                    "[SERVER] Failed to start dedicated server."
                );

                return;
            }

            Debug.Log(
                "[SERVER] Dedicated server started successfully."
            );
            RoomNetworkBridge roomNetworkBridge = Instantiate(roomNetworkBridgePrefab);
            NetworkObject networkObject = roomNetworkBridge.GetComponent<NetworkObject>();
            networkObject.Spawn();
            giftNetworkBridgeInstance = Instantiate(giftNetworkBridgePrefab);
            giftNetworkBridgeInstance.Spawn();
            Debug.Log(
                $"[ROOM-NETWORK] RoomNetworkBridge spawned. NetworkObjectId={networkObject.NetworkObjectId}"
            );
            roomRequestHandler.SetRoomNetworkBridge(roomNetworkBridge);
        }
    }
}