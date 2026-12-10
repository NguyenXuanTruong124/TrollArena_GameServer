using System;
using TrollArena.Server.Gameplay;
using TrollArena.Server.Gift;
using TrollArena.Server.Item;
using TrollArena.Server.Room;
using TrollArena.Server.Session;
using TrollArena.Server.Spawn;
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
    [SerializeField] private ServerMapController serverMapController;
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
    [SerializeField] private ServerMatchManager serverMatchManager;
    public event Action<GameRoom> PlayersSpawned;

    private void OnEnable()
    {
        roomManager.RoomStateChanged += HandleRoomStateChanged;
        roomManager.RoomRemoved += DespawnPlayers;
        if (serverMatchManager != null)
        {
            serverMatchManager.MatchReady += HandleMatchReady;
        }

    }

    private void OnDisable()
    {
        roomManager.RoomStateChanged -= HandleRoomStateChanged;
        roomManager.RoomRemoved -= DespawnPlayers;
        if (serverMatchManager != null)
        {
            serverMatchManager.MatchReady -= HandleMatchReady;
        }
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
    private bool SpawnPlayers(GameRoom room)
    {
        if (room == null || room.RoomState != RoomState.IN_MATCH) return false;
        if (NetworkManager.Singleton == null ||
    !NetworkManager.Singleton.IsServer)
            return false;
        if (playerPrefab == null || playerSessionManager == null)
        {
            Debug.LogError("[PLAYER SPAWN] Missing dependencies.");
            return false;
        }
        if (serverMapController == null || !serverMapController.IsMapReady ||
    serverMapController.ActiveMapId != room.SelectedMapId)
        {
            Debug.LogError("[PLAYER SPAWN] ServerMapController missing.");
            return false;
        }

        //// Kích hoạt map trước khi lấy Spawn Point.
        //if (!serverMapController.ActivateMap(room.SelectedMapId))
        //{
        //    Debug.LogError(
        //        $"[PLAYER SPAWN] Cannot activate map {room.SelectedMapId}"
        //    );
        //    return false;
        //}

        var mapSpawns = serverMapController.ActiveSpawnPoints;

        if (mapSpawns == null)
        {
            Debug.LogError("[PLAYER SPAWN] ActiveSpawnPoints missing.");
            return false;
        }

        Transform[] activeFfaSpawns = mapSpawns.FfaSpawnPoints;
        Transform[] activeTeamASpawns = mapSpawns.TeamASpawnPoints;
        Transform[] activeTeamBSpawns = mapSpawns.TeamBSpawnPoints;

        int ffaIndex = 0;
        int teamAIndex = 0;
        int teamBIndex = 0;

        int requiredFfa = 0;
        int requiredTeamA = 0;
        int requiredTeamB = 0;

        foreach (RoomPlayer player in room.Players.Values)
        {
            if (player == null)
                return false;

            if (room.GameMode == GameMode.FFA)
            {
                requiredFfa++;
            }
            else if (room.GameMode == GameMode.TEAM_2V2)
            {
                if (player.PlayerTeam == PlayerTeam.TEAM_A)
                    requiredTeamA++;
                else if (player.PlayerTeam == PlayerTeam.TEAM_B)
                    requiredTeamB++;
                else
                    return false;
            }
            else
            {
                return false;
            }
        }

        if (!HasValidSpawnPoints(activeFfaSpawns, requiredFfa) ||
            !HasValidSpawnPoints(activeTeamASpawns, requiredTeamA) ||
            !HasValidSpawnPoints(activeTeamBSpawns, requiredTeamB))
        {
            Debug.LogError(
                $"[PLAYER SPAWN] Insufficient spawn points for Room={room.RoomId}"
            );
            return false;
        }

        foreach (RoomPlayer roomPlayer in room.Players.Values)
        {
            //Transform spawnPoint = null;
            //if (room.GameMode == GameMode.FFA)
            //{
            //    if (ffaIndex >= ffaSpawnPoints.Length) return;
            //    spawnPoint = ffaSpawnPoints[ffaIndex];
            //    ffaIndex++;
            //} else if (room.GameMode == GameMode.TEAM_2V2)
            //{
            //    if (roomPlayer.PlayerTeam == PlayerTeam.TEAM_A)
            //    {
            //        if (teamAIndex >= teamASpawnPoints.Length) return;
            //        spawnPoint = teamASpawnPoints[teamAIndex];
            //        teamAIndex++;
            //    } else if (roomPlayer.PlayerTeam == PlayerTeam.TEAM_B)
            //    {
            //        if (teamBIndex >= teamBSpawnPoints.Length) return;
            //        spawnPoint = teamBSpawnPoints[teamBIndex];
            //        teamBIndex++;
            //    }
            //}

            Transform spawnPoint = null;

            if (room.GameMode == GameMode.FFA)
            {
                if (activeFfaSpawns == null ||
                    ffaIndex >= activeFfaSpawns.Length)
                {
                    Debug.LogError("[PLAYER SPAWN] FFA spawn points insufficient.");
                    return false;
                }

                spawnPoint = activeFfaSpawns[ffaIndex++];
            }
            else if (room.GameMode == GameMode.TEAM_2V2)
            {
                if (roomPlayer.PlayerTeam == PlayerTeam.TEAM_A)
                {
                    if (activeTeamASpawns == null ||
                        teamAIndex >= activeTeamASpawns.Length)
                    {
                        Debug.LogError("[PLAYER SPAWN] Team A spawn points insufficient.");
                        return false;
                    }

                    spawnPoint = activeTeamASpawns[teamAIndex++];
                }
                else if (roomPlayer.PlayerTeam == PlayerTeam.TEAM_B)
                {
                    if (activeTeamBSpawns == null ||
                        teamBIndex >= activeTeamBSpawns.Length)
                    {
                        Debug.LogError("[PLAYER SPAWN] Team B spawn points insufficient.");
                        return false;
                    }

                    spawnPoint = activeTeamBSpawns[teamBIndex++];
                }
            }

            if (spawnPoint == null) return false;
            playerSessionManager.TryGetSession(roomPlayer.ClientId, out var session);
            if (roomPlayer.PlayerObject != null && roomPlayer.PlayerObject.IsSpawned)
            {
                if (session != null) session.PlayerObject = roomPlayer.PlayerObject;
                continue;
            }
            Vector3 worldSpawnPosition = spawnPoint.position + room.WorldOffset;
            NetworkObject playerInstance = Instantiate(playerPrefab, worldSpawnPosition, spawnPoint.rotation);
            Debug.Log(
    $"[PLAYER SPAWN] Room={room.RoomId} | " +
    $"Client={roomPlayer.ClientId} | " +
    $"WorldPos={worldSpawnPosition}"
);
            NetworkPlayerState networkPlayerState = playerInstance.GetComponent<NetworkPlayerState>();
            NetworkPlayerMovement networkMovement = playerInstance.GetComponent<NetworkPlayerMovement>();
            if (networkPlayerState == null || networkMovement == null) {
                Destroy(playerInstance.gameObject);
                return false;
            }
            string roomId = room.RoomId;

            playerInstance.CheckObjectVisibility = clientId =>
            {
                return IsClientInRoom(clientId, roomId);
            };

            playerInstance.DontDestroyWithOwner = true;
            if (session != null && roomPlayer.IsConnected && NetworkManager.Singleton.ConnectedClients.ContainsKey(roomPlayer.ClientId))
                playerInstance.SpawnWithOwnership(roomPlayer.ClientId);
            else playerInstance.Spawn();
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
            

            if (networkMovement == null)
            {
                Debug.LogError(
                    $"[SPAWN] NetworkPlayerMovement missing. ClientId={roomPlayer.ClientId}"
                );

                playerInstance.Despawn(true);
                continue;
            }

            networkPlayerState.PlayerId.Value = roomPlayer.PlayerId;
            networkPlayerState.IsAlive.Value = true;
            if (session != null) session.PlayerObject = playerInstance;
            roomPlayer.BindPlayerObject(playerInstance);
            RoomManager.ReconnectDiagnostic("CHARACTER_SPAWN", roomPlayer, $"SpawnReason=MatchReady | IsPlayerObject={playerInstance.IsPlayerObject} | DontDestroyWithOwner={playerInstance.DontDestroyWithOwner} | SessionCharacterObjectId={session?.PlayerObject?.NetworkObjectId}");

            Debug.Log(
                $"[PLAYER BINDING] Room={room.RoomId} | " +
                $"UserId={roomPlayer.UserId} | " +
                $"ClientId={roomPlayer.ClientId} | " +
                $"NetworkObjectId={playerInstance.NetworkObjectId}"
            );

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

        foreach (RoomPlayer roomPlayer in room.Players.Values)
        {
            playerSessionManager.TryGetSession(roomPlayer.ClientId, out var session);
            if (roomPlayer.PlayerObject == null || !roomPlayer.PlayerObject.IsSpawned)
            {
                Debug.LogError(
                    $"[PLAYER SPAWN] Player not spawned. " +
                    $"ClientId={roomPlayer.ClientId}"
                );

                return false;
            }
            if (session != null && roomPlayer.PlayerObject != session.PlayerObject)
            {
                Debug.LogError(
                    $"[PLAYER BINDING] Character reference mismatch. " +
                    $"ClientId={roomPlayer.ClientId}"
                );

                return false;
            }
        }

        Debug.Log(
            $"[PLAYER SPAWN] All players spawned. " +
            $"Room={room.RoomId}, Count={room.Players.Count}"
        );

        return true;
    }
        private void HandleRoomStateChanged(GameRoom room)
    {
        if (room == null) return;

        switch (room.RoomState)
        {
            //case RoomState.IN_MATCH:
            //    SpawnPlayers(room);
            //    break;

            case RoomState.ENDED:
            case RoomState.LOBBY:
                DespawnPlayers(room);
                break;
        }
    }

    private void DespawnPlayers(GameRoom room)
    {
        if (room == null) return;
        //if (playerSessionManager == null) return;

        foreach (RoomPlayer roomPlayer in room.MatchParticipants.Count > 0 ? room.MatchParticipants.Values : room.Players.Values)
        {
            if (roomPlayer == null) continue;

            if (!playerSessionManager.TryGetSession(
                    roomPlayer.ClientId,
                    out var session))
            {
                //continue;
            }

            //NetworkObject playerObject = session.PlayerObject;
            NetworkObject playerObject = roomPlayer.PlayerObject;
            if (playerObject == null && session != null)
            {
                playerObject = session.PlayerObject;
            }
            //NetworkPlayerDeath playerDeath = playerObject.GetComponent<NetworkPlayerDeath>();
            if(playerObject != null)
            {
                NetworkPlayerDeath playerDeath = playerObject.GetComponent<NetworkPlayerDeath>();
                if (playerDeath != null)
                {
                    playerDeath.ServerPlayerDied -= HandlePlayerDied;
                }
                if (playerObject.IsSpawned)
                {
                    playerObject.Despawn(true);
                }
                else
                {
                    Destroy(playerObject.gameObject);
                }
            }
            

            //if (playerObject == null) continue;

            

            //session.PlayerObject = null;

            //Debug.Log(
            //    $"[PLAYER SPAWN] Player despawned | " +
            //    $"ClientId={roomPlayer.ClientId}"
            //);
            roomPlayer.ClearPlayerObject();

            if (session != null)
            {
                session.PlayerObject = null;
            }

            Debug.Log(
                $"[PLAYER SPAWN] Player cleanup | " +
                $"UserId={roomPlayer.UserId} | " +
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

    public void CleanupPermanentlyRemovedPlayer(RoomPlayer participant, PlayerSession session)
    {
        if (participant == null || participant.ConnectionState != PlayerConnectionState.PermanentlyRemoved)
            return;
        NetworkObject playerObject = participant.PlayerObject;
        participant.ClearPlayerObject();
        if (session != null && session.PlayerObject == playerObject)
            session.PlayerObject = null;
        if (playerObject == null) return;
        NetworkPlayerDeath death = playerObject.GetComponent<NetworkPlayerDeath>();
        if (death != null) death.ServerPlayerDied -= HandlePlayerDied;
        if (playerObject.IsSpawned) playerObject.Despawn(true);
        else Destroy(playerObject.gameObject);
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

    private void HandleMatchReady(GameRoom room)
    {
        if (room == null || room.RoomState != RoomState.IN_MATCH) return;

        if (!SpawnPlayers(room))
        {
            Debug.LogError(
                $"[PLAYER SPAWN] Failed to spawn players. " +
                $"Room={room.RoomId}"
            );
            return;
        }
        PlayersSpawned?.Invoke(room);
    }
    public NetworkObject SpawnPlayerForRejoin(GameRoom room, RoomPlayer roomPlayer, PlayerSession session)
    {
        if (room == null || roomPlayer == null || playerPrefab == null || session == null) return null;
        if (roomPlayer.ClientId != session.ClientId ||
        string.IsNullOrEmpty(roomPlayer.UserId) ||
        roomPlayer.UserId != session.UserId)
        {
            Debug.LogWarning(
                "[PLAYER REJOIN] Participant identity mismatch."
            );

            return null;
        }

        NetworkObject existingPlayer = roomPlayer.PlayerObject;

        if (existingPlayer != null && existingPlayer.IsSpawned)
        {
            Debug.LogWarning(
                $"[PLAYER REJOIN] Character already exists. " +
                $"UserId={roomPlayer.UserId}. " +
                "Use existing character restoration instead."
            );

            return null;
        }
        Transform spawnPoint = null;
        var mapSpawns = serverMapController != null ? serverMapController.ActiveSpawnPoints : null;
        if (mapSpawns != null)
        {
            if (mapSpawns.FfaSpawnPoints != null && mapSpawns.FfaSpawnPoints.Length > 0)
            {
                spawnPoint = mapSpawns.FfaSpawnPoints[0];
            }
            else if (mapSpawns.TeamASpawnPoints != null && mapSpawns.TeamASpawnPoints.Length > 0)
            {
                spawnPoint = mapSpawns.TeamASpawnPoints[0];
            }
        }
        else if (ffaSpawnPoints != null && ffaSpawnPoints.Length > 0)
        {
            spawnPoint = ffaSpawnPoints[0];
        }

        Vector3 worldSpawnPosition = (spawnPoint != null ? spawnPoint.position : Vector3.zero) + room.WorldOffset;
        Quaternion spawnRotation = spawnPoint != null ? spawnPoint.rotation : Quaternion.identity;

        NetworkObject playerInstance = Instantiate(playerPrefab, worldSpawnPosition, spawnRotation);
        playerInstance.DontDestroyWithOwner = true;

        string roomId = room.RoomId;
        playerInstance.CheckObjectVisibility = clientId => IsClientInRoom(clientId, roomId);
        playerInstance.SpawnWithOwnership(session.ClientId);

        NetworkPlayerState networkPlayerState = playerInstance.GetComponent<NetworkPlayerState>();
        if (networkPlayerState != null)
        {
            networkPlayerState.PlayerId.Value = session.PlayerId;
            networkPlayerState.IsAlive.Value = true;
        }

        ServerMagnetSystem magnetSystem = playerInstance.GetComponent<ServerMagnetSystem>();
        if (magnetSystem != null && giftSpawnSystem != null && giftPickupSystem != null && giftNetworkBridge != null)
        {
            magnetSystem.ServerInitialize(giftSpawnSystem, giftPickupSystem, giftNetworkBridge);
        }

        session.PlayerObject = playerInstance;
        roomPlayer.BindPlayerObject(playerInstance);
        RoomManager.ReconnectDiagnostic("CHARACTER_SPAWN", roomPlayer, $"SpawnReason=LegacyRejoinFallback | IsPlayerObject={playerInstance.IsPlayerObject} | DontDestroyWithOwner={playerInstance.DontDestroyWithOwner} | SessionCharacterObjectId={session.PlayerObject?.NetworkObjectId}");
        NetworkPlayerDeath playerDeath = playerInstance.GetComponent<NetworkPlayerDeath>();
        if (playerDeath != null)
        {
            playerDeath.ServerPlayerDied -= HandlePlayerDied;
            playerDeath.ServerPlayerDied += HandlePlayerDied;
        }

        Debug.Log($"[PLAYER SPAWN] Rejoined player spawned. ClientId={session.ClientId}, PlayerId={session.PlayerId}");
        return playerInstance;
    }

    private static bool HasValidSpawnPoints(
    Transform[] points,
    int required)
    {
        if (required == 0)
            return true;

        if (points == null || points.Length < required)
            return false;

        for (int i = 0; i < required; i++)
        {
            if (points[i] == null)
                return false;
        }

        return true;
    }
}

