using System;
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
using Unity.Netcode.Transports.UTP;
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
        [Header("Chat")]
        [SerializeField] private NetworkObject chatNetworkBridgePrefab;
        private NetworkObject chatNetworkBridgeInstance;
        [SerializeField] private RoomManager roomManager;
        [Header("Player Spawn")]
        [SerializeField] private PlayerSpawnSystem playerSpawnSystem;

        [Header("Backend Config")]
        [SerializeField] private string backendUrl = "https://api-capstone-mini.kaelvercula.me";
        [SerializeField] private string serverToken = "trollarena_secure_cleanup_token_2026";

        private void Awake()
        {
            ApplyBackendConfig();
        }

        private void ApplyBackendConfig()
        {
            var envUrl = Environment.GetEnvironmentVariable("TROLLARENA_MANAGER_URL");
            if (!string.IsNullOrEmpty(envUrl)) backendUrl = envUrl;

            var envToken = Environment.GetEnvironmentVariable("TROLLARENA_CLEANUP_TOKEN");
            if (!string.IsNullOrEmpty(envToken)) serverToken = envToken;

            string normalizedUrl = string.IsNullOrWhiteSpace(backendUrl) ? "" : backendUrl.TrimEnd('/');

            if (playerSessionManager != null)
                playerSessionManager.ConfigureBackend(normalizedUrl, serverToken);

            if (matchResultNetworkHandler != null)
                matchResultNetworkHandler.ConfigureBackend(normalizedUrl, serverToken);

            Debug.Log($"[SERVER] Backend config applied | Url={normalizedUrl}");
        }

        private void Start()
        {
#if UNITY_SERVER || UNITY_EDITOR
            StartDedicatedServer();
#endif
        }
        private ushort GetServerPort()
        {
            const ushort defaultPort = 7777;

            string[] args = Environment.GetCommandLineArgs();

            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-port")
                {
                    if (ushort.TryParse(args[i + 1], out ushort port)
                        && port > 0)
                    {
                        return port;
                    }

                    Debug.LogError(
                        $"[SERVER] Invalid port: {args[i + 1]}"
                    );

                    return defaultPort;
                }
            }

            return defaultPort;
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
            UnityTransport transport = networkManager.GetComponent<UnityTransport>();

            if (transport == null)
            {
                Debug.LogError(
                    "[SERVER] UnityTransport component not found."
                );
                return;
            }

            ushort serverPort = GetServerPort();
            transport.SetConnectionData("127.0.0.1", serverPort, "0.0.0.0");

            Debug.Log(
                $"[SERVER] Starting Dedicated Server on UDP port {serverPort}"
            );
            networkManager.NetworkConfig.ConnectionApproval = true;

            connectionApprovalHandler.Initialize(networkManager);
            playerSessionManager.Initialize(networkManager);
            clientSessionSpawner.Initialize(networkManager);
            if (roomManager == null)
            {
                Debug.LogError("[SERVER] RoomManager reference is missing.");
                return;
            }

            string assignedRoomId = GetAssignedRoomId();

            if (!string.IsNullOrWhiteSpace(assignedRoomId))
            {
                roomManager.SetAssignedRoomId(assignedRoomId);

                Debug.Log(
                    $"[SERVER] Assigned Room ID: {assignedRoomId}"
                );
            }
            Debug.Log(
    $"[SERVER DEBUG] Args: {string.Join(" ", Environment.GetCommandLineArgs())}"
);

            Debug.Log(
                $"[SERVER DEBUG] AssignedRoomId={assignedRoomId ?? "NULL"}"
            );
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
            if (chatNetworkBridgePrefab == null)
            {
                Debug.LogError("[CHAT] ChatNetworkBridge prefab not assigned.");
                return;
            }

            chatNetworkBridgeInstance = Instantiate(chatNetworkBridgePrefab);
            chatNetworkBridgeInstance.Spawn();

            Debug.Log("[CHAT] ChatNetworkBridge spawned.");
        }
        private string GetAssignedRoomId()
        {
            string[] args = Environment.GetCommandLineArgs();

            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-roomId")
                {
                    return args[i + 1];
                }
            }

            return null;
        }
    }
}