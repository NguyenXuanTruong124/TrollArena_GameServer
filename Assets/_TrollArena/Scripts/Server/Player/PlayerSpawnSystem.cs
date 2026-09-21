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
    [SerializeField] private Transform[] ffaSpawnPoints;
    [SerializeField] private Transform[] teamASpawnPoints;
    [SerializeField] private Transform[] teamBSpawnPoints;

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
            } else if(room.GameMode == GameMode.TEAM_2V2)
            {
                if(roomPlayer.PlayerTeam == PlayerTeam.TEAM_A)
                {
                    if(teamAIndex >= teamASpawnPoints.Length) return;
                    spawnPoint = teamASpawnPoints[teamAIndex];
                    teamAIndex++;
                } else if(roomPlayer.PlayerTeam == PlayerTeam.TEAM_B)
                {
                    if(teamBIndex >= teamBSpawnPoints.Length) return;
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
            NetworkObject playerInstance = Instantiate(playerPrefab);
            playerInstance.transform.position = spawnPoint.position;
            playerInstance.transform.rotation = spawnPoint.rotation;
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
