using System;
using System.Collections.Generic;
using TrollArena.Server.Connection;
using TrollArena.Server.Session;
using TrollArena.Shared.Network;
using Unity.Netcode;
using UnityEngine;

public class PlayerSessionManager : MonoBehaviour
{
    [SerializeField] private ConnectionApprovalHandler connectionApprovalHandler;

    private readonly Dictionary<ulong, PlayerSession> sessions = new();

    private NetworkManager networkManager;

    public event Action<ulong> PlayerSessionRemoved;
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
        PlayerSession session = new PlayerSession(clientId, payload.playerId, payload.avatarId, payload.userId);
        sessions.Add(clientId, session);
        Debug.Log(
            "[SESSION] Player session created."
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
        sessions.Remove(clientId);
        connectionApprovalHandler.RemoveApprovedPayload(clientId);
        Debug.Log(
                $"[SESSION] Player session removed. " +
                $"ClientId={clientId}, " +
                $"PlayerId={session.PlayerId}"
            );
        PlayerSessionRemoved?.Invoke(clientId);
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

    public void UpdateSessionAvatar(ulong clientId, string avatarId)
    {
        if (sessions.TryGetValue(clientId, out PlayerSession session))
        {
            session.SetAvatarId(avatarId);
            Debug.Log($"[SESSION] Updated AvatarId for ClientId={clientId} to {avatarId}");
        }
    }

    public IEnumerable<PlayerSession> GetActiveSessions()
    {
        return sessions.Values;
    }
}
