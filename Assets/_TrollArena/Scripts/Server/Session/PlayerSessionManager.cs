using System;
using System.Collections;
using System.Collections.Generic;
using TrollArena.Server.Connection;
using TrollArena.Server.Room;
using TrollArena.Server.Session;
using TrollArena.Shared.Network;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Networking;

public class PlayerSessionManager : MonoBehaviour
{
    [SerializeField] private ConnectionApprovalHandler connectionApprovalHandler;
    [SerializeField] private RoomManager roomManager;
    [Header("Backend Sync")]

    private string backendUrl = "https://api-capstone-mini.kaelvercula.me";
    private string serverToken = "trollarena_secure_cleanup_token_2026";

    private readonly Dictionary<ulong, PlayerSession> sessions = new();

    private NetworkManager networkManager;

    public event Action<ulong> PlayerSessionRemoved;
    public event Action<PlayerSession, PlayerDisconnectType> PlayerDisconnected;

    public void ConfigureBackend(string url, string token)
    {
//<<<<<<< HEAD
//        var envUrl = Environment.GetEnvironmentVariable("TROLLARENA_BACKEND_URL");
//        backendUrl = ConnectionApprovalHandler.ResolveBackendBaseUrl(backendUrl, envUrl);
//        var envToken = Environment.GetEnvironmentVariable("TROLLARENA_CLEANUP_TOKEN");
//        if (!string.IsNullOrEmpty(envToken)) serverToken = envToken;
        if (roomManager == null) roomManager = FindFirstObjectByType<RoomManager>();
        if (!string.IsNullOrWhiteSpace(url)) backendUrl = url.TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(token)) serverToken = token;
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
        RoomPlayer diagnosticParticipant = null;
        roomManager?.TryResolveParticipant(clientId, out _, out diagnosticParticipant);
        ulong? diagnosticOwnerBefore = diagnosticParticipant?.PlayerObject?.OwnerClientId;
        PlayerDisconnectType disconnectType =
        ResolveAfterSynchronizationRecovery(session);
        RoomManager.ReconnectDiagnostic("DISCONNECT", diagnosticParticipant, $"Phase=BeforeCleanup | Classification={disconnectType} | LifecycleGate={roomManager?.ReconnectLifecycleEnabled} | OwnerBefore={diagnosticOwnerBefore} | SessionCharacterObjectId={session.PlayerObject?.NetworkObjectId}");

        Debug.Log(
            $"[DISCONNECT CLASSIFICATION] " +
            $"ClientId={clientId} | " +
            $"UserId={session.UserId} | " +
            $"Type={disconnectType}"
        );
        bool preserved = disconnectType == PlayerDisconnectType.TemporaryDisconnect &&
            roomManager != null && roomManager.ReconnectLifecycleEnabled && TryPreserveMatchParticipant(session);
        RoomManager.ReconnectDiagnostic("DISCONNECT", diagnosticParticipant, $"Phase=PreservationDecision | Classification={disconnectType} | SecurePreservation={preserved} | LegacyLeave={!preserved} | OwnerBefore={diagnosticOwnerBefore} | OwnerAfter={diagnosticParticipant?.PlayerObject?.OwnerClientId}");

        sessions.Remove(clientId);

        connectionApprovalHandler
            .RemoveApprovedPayload(clientId);

        Debug.Log(
            $"[SESSION] Player session removed. " +
            $"ClientId={clientId}"
        );

        // New event for the upcoming reconnect lifecycle.
        PlayerDisconnected?.Invoke(
            session,
            disconnectType
        );
        
        RoomManager.ReconnectDiagnostic("DISCONNECT", diagnosticParticipant, $"Phase=AfterLegacyCleanup | Classification={disconnectType} | SecurePreservation=false | LegacyLeave=true | OwnerBefore={diagnosticOwnerBefore}");

        // Tự động thông báo sang Backend giải phóng cờ is_in_match khi người chơi rớt mạng / tắt ngang
        if (!session.HasRequestedPermanentLeave && !string.IsNullOrEmpty(session.UserId))
        {
            StartCoroutine(NotifyBackendClearPlayer(session.UserId));
        }
        if (preserved) return;
        PlayerSessionRemoved?.Invoke(clientId);
    }

    private IEnumerator NotifyBackendClearPlayer(string userId)
    {
        if (backendUrl == null) { Debug.LogError("[BACKEND] BackendConfigurationInvalid; match clear was not sent."); yield break; }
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
    private PlayerDisconnectType ResolveDisconnectType(PlayerSession session)
    {
        if (session == null)
        {
            return PlayerDisconnectType.NormalDisconnect;
        }

        if (session.HasRequestedPermanentLeave)
        {
            return PlayerDisconnectType.PermanentLeave;
        }

        if (roomManager == null)
        {
            Debug.LogError(
                "[SESSION] RoomManager is missing."
            );

            return PlayerDisconnectType.NormalDisconnect;
        }

        if (!roomManager.TryGetRoomByClientId(
                session.ClientId,
                out GameRoom room))
        {
            return PlayerDisconnectType.NormalDisconnect;
        }

        if (room == null)
        {
            return PlayerDisconnectType.NormalDisconnect;
        }

        bool isActiveMatch =
            room.RoomState == RoomState.STARTING ||
            room.RoomState == RoomState.IN_MATCH;

        if (!isActiveMatch)
        {
            return PlayerDisconnectType.NormalDisconnect;
        }

        if (!room.TryGetOriginalPlayer(
                session.UserId,
                out RoomPlayer participant))
        {
            return PlayerDisconnectType.NormalDisconnect;
        }

        if (participant.ClientId != session.ClientId)
        {
            return PlayerDisconnectType.NormalDisconnect;
        }

        if (participant.ConnectionState ==
            PlayerConnectionState.PermanentlyRemoved)
        {
            return PlayerDisconnectType.PermanentLeave;
        }

        return PlayerDisconnectType.TemporaryDisconnect;
    }
    private PlayerDisconnectType ResolveAfterSynchronizationRecovery(PlayerSession session)
    {
        FindFirstObjectByType<PlayerRestoreCoordinator>()?.RecoverUnconfirmedCompletion(session);
        return ResolveDisconnectType(session);
    }
    private bool TryPreserveMatchParticipant(
    PlayerSession session)
    {
        if (session == null || roomManager == null)
            return false;

        return roomManager.TryHandleTemporaryDisconnect(
            session.ClientId,
            session.UserId,
            out _
        );
    }
    public bool TryMarkPermanentLeaveRequested(ulong clientId)
    {
        if (!sessions.TryGetValue(
                clientId,
                out PlayerSession session))
        {
            return false;
        }

        if (session.HasRequestedPermanentLeave) return true;
        session.MarkPermanentLeaveRequested();
        if (!string.IsNullOrEmpty(session.UserId))
            StartCoroutine(NotifyBackendClearPlayer(session.UserId));

        Debug.Log(
            $"[SESSION] Permanent leave requested | " +
            $"ClientId={clientId}"
        );

        return true;
    }
}
