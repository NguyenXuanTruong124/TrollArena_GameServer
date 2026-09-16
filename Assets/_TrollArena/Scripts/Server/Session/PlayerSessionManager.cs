using System.Collections.Generic;
using TrollArena.Server.Connection;
using TrollArena.Server.Session;
using TrollArena.Shared.Network;
using Unity.Netcode;
using UnityEngine;
using TrollArena.Shared.Player;

public class PlayerSessionManager : MonoBehaviour
{
    [SerializeField]
    private NetworkObject playerPrefab;

    [SerializeField]
    private ConnectionApprovalHandler connectionApprovalHandler;

    private readonly Dictionary<ulong, PlayerSession> sessions = new();

    private NetworkManager networkManager;

    public void Initialize(NetworkManager manager)
    {
        networkManager = manager;

        networkManager.OnClientConnectedCallback +=
            OnClientConnected;

        networkManager.OnClientDisconnectCallback +=
            OnClientDisconnected;
        Debug.Log(
            "[SESSION] Player session manager initialized."
        );
    }

    private void OnClientConnected(ulong clientId)
    {
        Debug.Log(
            $"[SESSION] Client connected. ClientId={clientId}"
        );
        if(!connectionApprovalHandler.TryGetApprovedPayload(clientId, out ConnectionPayload payload))
        {
            Debug.LogError(
                    $"[SESSION] Approved payload not found. " +
                    $"ClientId={clientId}"
                );
            return;
        }
        if (sessions.ContainsKey(clientId))
        {
            Debug.LogWarning(
                    $"[SESSION] Session already exists. " +
                    $"ClientId={clientId}"
                );
            return;
        }
        SpawnPlayer(clientId, payload.playerId);
    }

    private void SpawnPlayer(ulong clientId, string playerId)
    {
        NetworkObject playerInstance = Instantiate(playerPrefab);
        
        playerInstance.SpawnAsPlayerObject(clientId, true);
        NetworkPlayerState playerState = playerInstance.GetComponent<NetworkPlayerState>();
        if (playerState == null)
        {
            Debug.Log("[SESSION] NetworkPlayerState not found on player prefab");
            Destroy(playerInstance.gameObject);
            return;
        }
        playerState.PlayerId.Value = playerId;
        playerState.IsAlive.Value = true;   
        
        PlayerSession session = new PlayerSession(clientId, playerId);
        session.PlayerObject = playerInstance;
        sessions.Add(clientId, session);
        Debug.Log(
                $"[SESSION] Player session created. " +
                $"ClientId={clientId}, " +
                $"PlayerId={playerId}"
            );
    }

    private void OnClientDisconnected(ulong clientId)
    {
        Debug.Log(
                $"[SESSION] Client disconnected. " +
                $"ClientId={clientId}"
            );
        if(!sessions.TryGetValue(clientId, out PlayerSession session))
        {
            connectionApprovalHandler.RemoveApprovedPayload(clientId);
            return;
        }
        if(session.PlayerObject != null && session.PlayerObject.IsSpawned)
        {
            session.PlayerObject.Despawn(true);
        }
        sessions.Remove(clientId);
        connectionApprovalHandler.RemoveApprovedPayload(clientId);
        Debug.Log(
                $"[SESSION] Player session removed. " +
                $"ClientId={clientId}, " +
                $"PlayerId={session.PlayerId}"
            );
    }

    private void OnDestroy()
    {
        if (networkManager == null) return;
        networkManager.OnClientConnectedCallback -= OnClientConnected;
        networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
    }

    public bool TryGetSession(ulong clientId, out PlayerSession session)
    {
        return sessions.TryGetValue(clientId, out session);
    }
}
