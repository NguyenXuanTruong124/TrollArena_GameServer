using System.Collections;
using System.Collections.Generic;
using TrollArena.Server.Gameplay;
using TrollArena.Server.Room;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

public class PlayerRespawnSystem : MonoBehaviour
{
    [Header("Dependencies")]
    [SerializeField] private RoomManager roomManager;
    [SerializeField] private PlayerSessionManager playerSessionManager;
    [SerializeField] private ServerMapController serverMapController;
    [Header("Spawn Points")]
    [SerializeField] private Transform[] ffaSpawnPoints;
    [SerializeField] private Transform[] teamASpawnPoints;
    [SerializeField] private Transform[] teamBSpawnPoints;

    [Header("Respawn Settings")]
    [SerializeField] private float respawnDelay = 5f;
    [SerializeField] private float ackTimeout = 5f;
    [SerializeField] private float spawnClearanceRadius = 2f;

    private readonly Dictionary<RoomPlayer, Coroutine> pendingRespawns = new();

    public void HandlePlayerDeath(ulong clientId)
    {
        if (roomManager == null || !roomManager.TryResolveParticipant(clientId, out _, out RoomPlayer participant) ||
            pendingRespawns.ContainsKey(participant)) return;

        pendingRespawns[participant] = StartCoroutine(RespawnRoutine(participant));

        Debug.Log($"[RESPAWN] Scheduled ClientId={clientId}");
    }

    private IEnumerator RespawnRoutine(RoomPlayer participant)
    {
        yield return new WaitForSeconds(respawnDelay);
        ulong clientId = participant.GameplayClientId;

        if (!TryGetRespawnContext(
                clientId,
                out NetworkObject playerObject,
                out Transform spawnPoint,
                out Vector3 worldOffset))
        {
            Debug.LogWarning(
                $"[RESPAWN] Invalid context ClientId={clientId}"
            );

            pendingRespawns.Remove(participant);
            yield break;
        }

        NetworkPlayerHealth health = playerObject.GetComponent<NetworkPlayerHealth>();

        NetworkPlayerState state = playerObject.GetComponent<NetworkPlayerState>();

        ServerPlayerMovement movement = playerObject.GetComponent<ServerPlayerMovement>();

        NetworkPlayerMovement networkMovement = playerObject.GetComponent<NetworkPlayerMovement>();

        if (health == null || state == null ||
            movement == null || networkMovement == null)
        {
            Debug.LogError(
                $"[RESPAWN] Missing component ClientId={clientId}"
            );

            pendingRespawns.Remove(participant);
            yield break;
        }

        bool acknowledged = false;

        void HandleAck()
        {
            acknowledged = true;
        }

        networkMovement.RespawnAcknowledged += HandleAck;

        movement.ServerTeleportForRespawn(
            spawnPoint.position + worldOffset,
            spawnPoint.rotation
        );

        Debug.Log($"[RESPAWN] Teleport sent ClientId={clientId}");

        float elapsed = 0f;

        while (!acknowledged && elapsed < ackTimeout)
        {
            if (playerObject != null && (!participant.IsConnected || playerObject.OwnerClientId != participant.ClientId ||
                !NetworkManager.Singleton.ConnectedClients.ContainsKey(participant.ClientId)))
            { networkMovement.ServerCompleteOfflineRespawn(); acknowledged = true; break; }
            if (playerObject == null || !playerObject.IsSpawned)
                break;

            elapsed += Time.deltaTime;
            yield return null;
        }

        if (networkMovement != null)
        {
            networkMovement.RespawnAcknowledged -= HandleAck;
        }

        if (!acknowledged ||
            !TryGetRespawnContext(
                participant.GameplayClientId,
                out NetworkObject currentPlayer,
                out _,
                out _) ||
            currentPlayer != playerObject)
        {
            Debug.LogWarning(
                $"[RESPAWN] Cancelled or ACK timeout ClientId={clientId}"
            );

            pendingRespawns.Remove(participant);
            yield break;
        }

        state.ServerClearTemporaryEffects();
        health.ServerRestoreFullHealth();
        state.IsAlive.Value = true;

        Debug.Log($"[RESPAWN] Completed ClientId={clientId}");

        pendingRespawns.Remove(participant);
    }
    private float GetNearestPlayerDistance(
    Vector3 position,
    ulong clientId)
    {
        float nearestDistance = float.PositiveInfinity;

        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null || !manager.IsServer)
            return 0f;

        foreach (NetworkObject obj in
            manager.SpawnManager.SpawnedObjectsList)
        {
            if (obj == null || !obj.IsSpawned)
                continue;

            NetworkPlayerState state =
                obj.GetComponent<NetworkPlayerState>();

            if (state == null)
                continue;

            if (roomManager.ResolveCharacter(obj)?.HasTransportIdentity(clientId) == true)
                continue;

            float distance = Vector3.Distance(
                position,
                obj.transform.position
            );

            nearestDistance = Mathf.Min(
                nearestDistance,
                distance
            );
        }

        return nearestDistance;
    }
    private Transform SelectSafeSpawnPoint(
    Transform[] spawnPoints,
    Vector3 worldOffset,
    ulong clientId)
    {
        if (spawnPoints == null || spawnPoints.Length == 0)
            return null;

        List<Transform> safePoints = new();

        Transform bestFallback = null;
        float bestDistance = -1f;

        foreach (Transform point in spawnPoints)
        {
            if (point == null)
                continue;

            Vector3 position = point.position + worldOffset;

            float distance = GetNearestPlayerDistance(
                position,
                clientId
            );

            if (distance >= spawnClearanceRadius)
            {
                safePoints.Add(point);
            }

            if (distance > bestDistance)
            {
                bestDistance = distance;
                bestFallback = point;
            }
        }

        if (safePoints.Count > 0)
        {
            return safePoints[
                Random.Range(0, safePoints.Count)
            ];
        }

        Debug.LogWarning(
            $"[RESPAWN] No free spawn point | " +
            $"Client={clientId} | " +
            $"BestDistance={bestDistance:F2}"
        );

        return bestFallback;
    }
    private bool TryGetRespawnContext(
        ulong clientId,
        out NetworkObject playerObject,
        out Transform spawnPoint,
        out Vector3 worldOffset)
    {
        playerObject = null;
        spawnPoint = null;
        worldOffset = Vector3.zero;
        if (roomManager == null)
            return false;

        if (!roomManager.TryResolveParticipant(clientId, out GameRoom room, out RoomPlayer roomPlayer))
            return false;

        if (room == null || room.RoomState != RoomState.IN_MATCH)
            return false;
        worldOffset = room.WorldOffset;
        if (roomPlayer.ConnectionState == PlayerConnectionState.PermanentlyRemoved) return false;
        playerObject = roomPlayer.PlayerObject;

        if (playerObject == null || !playerObject.IsSpawned)
            return false;

        if (serverMapController == null)
        {
            Debug.LogError("[RESPAWN] ServerMapController missing.");
            return false;
        }

        // Không tự ActivateMap ở đây.
        // Map phải được kích hoạt trước khi trận đấu bắt đầu.
        if (serverMapController.ActiveMapId != room.SelectedMapId)
        {
            Debug.LogError(
                $"[RESPAWN] Map mismatch. " +
                $"Room={room.SelectedMapId}, " +
                $"Active={serverMapController.ActiveMapId}"
            );
            return false;
        }

        MapSpawnPoints mapSpawns =
            serverMapController.ActiveSpawnPoints;

        if (mapSpawns == null)
        {
            Debug.LogError("[RESPAWN] ActiveSpawnPoints missing.");
            return false;
        }

        Transform[] spawnPoints = null;

        if (room.GameMode == GameMode.FFA)
        {
            spawnPoints = mapSpawns.FfaSpawnPoints;
        }
        else if (room.GameMode == GameMode.TEAM_2V2)
        {
            if (roomPlayer.PlayerTeam == PlayerTeam.TEAM_A)
            {
                spawnPoints = mapSpawns.TeamASpawnPoints;
            }
            else if (roomPlayer.PlayerTeam == PlayerTeam.TEAM_B)
            {
                spawnPoints = mapSpawns.TeamBSpawnPoints;
            }
        }
        spawnPoint = SelectSafeSpawnPoint(spawnPoints, worldOffset, clientId);
        return spawnPoint != null;
        //if (spawnPoints == null || spawnPoints.Length == 0)
        //    return false;

        //List<Transform> validPoints = new();

        //foreach (Transform point in spawnPoints)
        //{
        //    if (point != null)
        //        validPoints.Add(point);
        //}

        //if (validPoints.Count == 0)
        //    return false;

        //spawnPoint = validPoints[
        //    Random.Range(0, validPoints.Count)
        //];

        //return true;

    }
    public bool TryGetSafeRespawnPose(
    ulong clientId,
    out Vector3 position,
    out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;

        if (!TryGetRespawnContext(
                clientId,
                out _,
                out Transform spawnPoint,
                out Vector3 worldOffset))
        {
            return false;
        }

        position = spawnPoint.position + worldOffset;
        rotation = spawnPoint.rotation;

        Debug.Log(
            $"[SAFE RESPAWN] Client={clientId} | " +
            $"Point={spawnPoint.name} | " +
            $"Position={position}"
        );

        return true;
    }
    private void OnDisable()
    {
        foreach (Coroutine coroutine in pendingRespawns.Values)
        {
            if (coroutine != null)
                StopCoroutine(coroutine);
        }

        pendingRespawns.Clear();
    }
}
