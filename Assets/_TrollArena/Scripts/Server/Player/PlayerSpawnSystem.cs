using TrollArena.Server.Gift;
using TrollArena.Server.Item;
using TrollArena.Server.Room;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

public class PlayerSpawnSystem : MonoBehaviour
{
    [SerializeField] private NetworkObject playerPrefab;
    [SerializeField] private PlayerSessionManager playerSessionManager;
    [SerializeField] private RoomManager roomManager;
    [SerializeField] private Transform[] matchStartSpawnPoints;
    [SerializeField] private Transform[] ffaSpawnPoints;
    [SerializeField] private Transform[] teamASpawnPoints;
    [SerializeField] private Transform[] teamBSpawnPoints;
    [SerializeField] private PlayerDeathDropHandler playerDeathDropHandler;
    [SerializeField] private PlayerRespawnSystem playerRespawnSystem;
    [Header("Magnet Dependencies")]
    [SerializeField] private ScoringGiftSpawnSystem giftSpawnSystem;
    [SerializeField] private GiftPickupSystem giftPickupSystem;
    [SerializeField] private GiftNetworkBridge giftNetworkBridge;

    private void OnEnable()
    {
        roomManager.RoomStateChanged += HandleRoomStateChanged;

    }

    private void OnDisable()
    {
        roomManager.RoomStateChanged -= HandleRoomStateChanged;
    }
    private bool IsClientInRoom(ulong clientId, string roomId)
    {
        if (roomManager == null)
            return false;

        if (!roomManager.TryGetRoomByClientId(
                clientId, out GameRoom clientRoom))
            return false;

        return clientRoom != null &&
               clientRoom.RoomId == roomId;
    }
    private void SpawnPlayers(GameRoom room)
    {
        if (room == null) return;
        if (room.RoomState != RoomState.IN_MATCH) return;
        int ffaIndex = 0;
        int teamAIndex = 0;
        int teamBIndex = 0;
        foreach (RoomPlayer roomPlayer in room.Players.Values)
        {
            Transform spawnPoint = null;
            if (room.GameMode == GameMode.FFA)
            {
                if (ffaIndex >= ffaSpawnPoints.Length) return;
                spawnPoint = ffaSpawnPoints[ffaIndex];
                ffaIndex++;
            } else if (room.GameMode == GameMode.TEAM_2V2)
            {
                if (roomPlayer.PlayerTeam == PlayerTeam.TEAM_A)
                {
                    if (teamAIndex >= teamASpawnPoints.Length) return;
                    spawnPoint = teamASpawnPoints[teamAIndex];
                    teamAIndex++;
                } else if (roomPlayer.PlayerTeam == PlayerTeam.TEAM_B)
                {
                    if (teamBIndex >= teamBSpawnPoints.Length) return;
                    spawnPoint = teamBSpawnPoints[teamBIndex];
                    teamBIndex++;
                }
            }
            if (spawnPoint == null) continue;
            if (!playerSessionManager.TryGetSession(roomPlayer.ClientId, out var session))
            {
                Debug.Log(
                    $"[SESSION] Can not find session");
                continue;
            }
            if (session.PlayerObject != null && session.PlayerObject.IsSpawned) continue;
            Vector3 worldSpawnPosition = spawnPoint.position + room.WorldOffset;
            NetworkObject playerInstance = Instantiate(playerPrefab, worldSpawnPosition, spawnPoint.rotation);
            Debug.Log(
    $"[PLAYER SPAWN] Room={room.RoomId} | " +
    $"Client={roomPlayer.ClientId} | " +
    $"WorldPos={worldSpawnPosition}"
);
            NetworkPlayerState networkPlayerState = playerInstance.GetComponent<NetworkPlayerState>();
            if (networkPlayerState == null) {
                Destroy(playerInstance.gameObject);
                continue;
            }
            string roomId = room.RoomId;

            playerInstance.CheckObjectVisibility = clientId =>
            {
                return IsClientInRoom(clientId, roomId);
            };

            playerInstance.SpawnWithOwnership(roomPlayer.ClientId);
            Debug.Log(
    $"[SPAWN DEBUG] " +
    $"Name={spawnPoint.name}, " +
    $"WorldPos={spawnPoint.position}, " +
    $"LocalPos={spawnPoint.localPosition}, " +
    $"Parent={spawnPoint.parent?.name}"
);
            ServerMagnetSystem magnetSystem = playerInstance.GetComponent<ServerMagnetSystem>();

            if (giftSpawnSystem == null || giftPickupSystem == null || giftNetworkBridge == null)
            {
                Debug.LogError("[MAGNET] Missing dependencies in PlayerSpawnSystem");
            }
            else if (magnetSystem != null)
            {
                magnetSystem.ServerInitialize(
                    giftSpawnSystem,
                    giftPickupSystem,
                    giftNetworkBridge
                );
            }
            NetworkPlayerMovement networkMovement = playerInstance.GetComponent<NetworkPlayerMovement>();

            if (networkMovement == null)
            {
                Debug.LogError(
                    $"[SPAWN] NetworkPlayerMovement missing. ClientId={roomPlayer.ClientId}"
                );

                playerInstance.Despawn(true);
                continue;
            }

            networkPlayerState.PlayerId.Value = session.PlayerId;
            networkPlayerState.IsAlive.Value = true;
            session.PlayerObject = playerInstance;
            NetworkPlayerDeath playerDeath = playerInstance.GetComponent<NetworkPlayerDeath>();

            if (playerDeath != null)
            {
                playerDeath.ServerPlayerDied -= HandlePlayerDied;
                playerDeath.ServerPlayerDied += HandlePlayerDied;
            }
            else
            {
                Debug.LogError(
                    $"[SPAWN] NetworkPlayerDeath missing | ClientId={roomPlayer.ClientId}"
                );
            }
        }
    }
        private void HandleRoomStateChanged(GameRoom room)
    {
        if (room == null) return;

        switch (room.RoomState)
        {
            case RoomState.IN_MATCH:
                SpawnPlayers(room);
                break;

            case RoomState.ENDED:
            case RoomState.LOBBY:
                DespawnPlayers(room);
                break;
        }
    }

    private void DespawnPlayers(GameRoom room)
    {
        if (room == null) return;
        if (playerSessionManager == null) return;

        foreach (RoomPlayer roomPlayer in room.Players.Values)
        {
            if (roomPlayer == null) continue;

            if (!playerSessionManager.TryGetSession(
                    roomPlayer.ClientId,
                    out var session))
            {
                continue;
            }

            NetworkObject playerObject = session.PlayerObject;
            if (playerObject == null) continue;
            NetworkPlayerDeath playerDeath = playerObject.GetComponent<NetworkPlayerDeath>();

            if (playerDeath != null)
            {
                playerDeath.ServerPlayerDied -= HandlePlayerDied;
            }

            if (playerObject == null) continue;

            if (playerObject.IsSpawned)
            {
                playerObject.Despawn(true);
            }
            else
            {
                Destroy(playerObject.gameObject);
            }

            session.PlayerObject = null;

            Debug.Log(
                $"[PLAYER SPAWN] Player despawned | " +
                $"ClientId={roomPlayer.ClientId}"
            );
        }
    }

    private void HandlePlayerDied(ulong clientId)
    {
        if (playerDeathDropHandler != null)
        {
            playerDeathDropHandler.HandlePlayerDeath(clientId);
        }
        else
        {
            Debug.LogError("[PLAYER DEATH] Drop handler is null");
        }
        if (playerRespawnSystem != null)
        {
            playerRespawnSystem.HandlePlayerDeath(clientId);
        }
        else
        {
            Debug.LogError("[RESPAWN] PlayerRespawnSystem is null");
        }
    }

    public void SetGiftNetworkBridge(GiftNetworkBridge bridge)
    {
        if (bridge == null || !bridge.IsSpawned)
        {
            Debug.LogError("[PLAYER SPAWN] Invalid GiftNetworkBridge");
            return;
        }

        giftNetworkBridge = bridge;

        Debug.Log("[PLAYER SPAWN] GiftNetworkBridge assigned successfully");
    }
}

