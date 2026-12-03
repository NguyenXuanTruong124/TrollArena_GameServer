using System;
using System.Collections;
using System.Collections.Generic;
using TrollArena.Server.Connection;
using TrollArena.Server.Session;
using TrollArena.Shared.Network;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Networking;

public class PlayerSessionManager : MonoBehaviour
{
    [SerializeField] private ConnectionApprovalHandler connectionApprovalHandler;

    [Header("Backend Sync")]
    [SerializeField] private string backendUrl = "http://127.0.0.1:3000";
    [SerializeField] private string serverToken = "trollarena_secure_cleanup_token_2026";

    private readonly Dictionary<ulong, PlayerSession> sessions = new();

    private NetworkManager networkManager;

    public event Action<ulong> PlayerSessionRemoved;

    private void Awake()
    {
        var envUrl = Environment.GetEnvironmentVariable("TROLLARENA_MANAGER_URL");
        if (!string.IsNullOrEmpty(envUrl)) backendUrl = envUrl.TrimEnd('/');
        var envToken = Environment.GetEnvironmentVariable("TROLLARENA_CLEANUP_TOKEN");
        if (!string.IsNullOrEmpty(envToken)) serverToken = envToken;
    }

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

        // Tự động thông báo sang Backend giải phóng cờ is_in_match khi người chơi rớt mạng / tắt ngang
        if (!string.IsNullOrEmpty(session.UserId))
        {
            StartCoroutine(NotifyBackendClearPlayer(session.UserId));
        }
    }

    private IEnumerator NotifyBackendClearPlayer(string userId)
    {
        string url = $"{backendUrl.TrimEnd('/')}/api/matches/clear";
        string json = $"{{\"userIds\":[\"{userId}\"]}}";

        using var request = new UnityWebRequest(url, "POST");
        byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(json);
        request.uploadHandler = new UploadHandlerRaw(bodyRaw);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.SetRequestHeader("x-server-token", serverToken);
        request.timeout = 5;

        yield return request.SendWebRequest();

        if (request.result == UnityWebRequest.Result.Success)
        {
            Debug.Log($"[SESSION DISCONNECT] 🏁 Đã giải phóng is_in_match = false cho UserId={userId} trên Backend!");
        }
        else
        {
            Debug.LogWarning($"[SESSION DISCONNECT] ⚠️ Không thể giải phóng is_in_match cho UserId={userId}: {request.error}");
        }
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
