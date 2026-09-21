using TrollArena.Server.Room;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

public class PlayerSpawnSystem : MonoBehaviour
{
    [SerializeField] private NetworkObject playerPrefab;
    [SerializeField] private PlayerSessionManager playerSessionManager;
    [SerializeField] private RoomManager roomManager;
    [SerializeField] private Transform[] spawnPoints;

    private void OnEnable()
    {
        roomManager.RoomStateChanged += HandleSpawnPlayer;
    }

    private void OnDisable()
    {
        roomManager.RoomStateChanged -= HandleSpawnPlayer;
    }

    private void HandleSpawnPlayer(GameRoom room)
    {
        if(room == null) return;
        if(room.RoomState != RoomState.IN_MATCH) return;
        int spawnIndex = 0;
        foreach(RoomPlayer roomPlayer in room.Players.Values)
        {
            if (!playerSessionManager.TryGetSession(roomPlayer.ClientId, out var session)) 
            {
                Debug.Log(
                    $"[SESSION] Can not find session");
                continue;
            }
            if (spawnIndex + 1 > spawnPoints.Length)
            {
                Debug.Log($"Not enough spawn point");
                return;
            }
            if(session.PlayerObject != null && session.PlayerObject.IsSpawned) continue;
            NetworkObject playerInstance = Instantiate(playerPrefab, spawnPoints[spawnIndex]);
            spawnIndex++;
            NetworkPlayerState networkPlayerState = playerInstance.GetComponent<NetworkPlayerState>();
            if (networkPlayerState == null) {
                Destroy(playerInstance.gameObject);
                continue;
            }
            playerInstance.SpawnWithOwnership(roomPlayer.ClientId);
            networkPlayerState.PlayerId.Value = session.PlayerId;
            networkPlayerState.IsAlive.Value = true;
            session.PlayerObject = playerInstance;
        }

    }
}
