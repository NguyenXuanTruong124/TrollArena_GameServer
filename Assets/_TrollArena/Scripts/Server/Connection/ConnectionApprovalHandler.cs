using System;
using System.Collections;
using System.Collections.Generic;
using TrollArena.Server.Room;
using TrollArena.Shared.Network;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Networking;

namespace TrollArena.Server.Connection
{
    public class ConnectionApprovalHandler : MonoBehaviour
    {
        private const string EXPECTED_PROTOCOL_VERSION = "1.3.0";
        [SerializeField] private string authenticationBaseUrl = "http://localhost:3000";
        private readonly Dictionary<ulong, uint> pendingAuthentications = new();
        private uint authenticationGeneration;
        [System.Serializable] private class AuthenticatedProfile { public string id; }

        private NetworkManager networkManager;

        private readonly Dictionary<ulong, ConnectionPayload> approvedPayloads = new();
        public void Initialize(NetworkManager manager)
        {
            networkManager = manager;

            networkManager.ConnectionApprovalCallback = ApprovalCheck;
            networkManager.OnClientConnectedCallback += OnClientConnected;
            networkManager.OnClientDisconnectCallback += OnClientDisconnected;
            Debug.Log(
                "[CONNECTION] Approval handler registered."
            );
        }

        private void ApprovalCheck(
            NetworkManager.ConnectionApprovalRequest request, 
            NetworkManager.ConnectionApprovalResponse response)
        {
            if (!TryParsePayload(
                request.Payload,
                out ConnectionPayload payload))
            {
                Reject(
                    response,
                    ConnectionRejectReasons.InvalidPayload
                );

                return;
            }

            string validationError =
                ValidatePayload(payload);

            if (validationError != null)
            {
                Reject(response, validationError);
                return;
            }
            if (string.IsNullOrWhiteSpace(payload.accessToken))
            { Reject(response, "AuthenticationRequired"); return; }
            response.Pending = true;
            uint generation = ++authenticationGeneration;
            pendingAuthentications[request.ClientNetworkId] = generation;
            StartCoroutine(Authenticate(request, response, payload, generation));
        }

        private IEnumerator Authenticate(NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response, ConnectionPayload payload, uint generation)
        {
            string baseUrl = ResolveBackendBaseUrl(authenticationBaseUrl, Environment.GetEnvironmentVariable("TROLLARENA_BACKEND_URL"));
            if (baseUrl == null) 
            { 
                pendingAuthentications.Remove(request.ClientNetworkId); 
                Reject(response, "BackendConfigurationInvalid"); 
                yield break; 
            }
            using var http = UnityWebRequest.Get(baseUrl.TrimEnd('/') + "/api/users/me");
            http.SetRequestHeader("Authorization", "Bearer " + payload.accessToken);
            http.timeout = Math.Max(1, Math.Min(8, (int)networkManager.NetworkConfig.ClientConnectionBufferTimeout - 1));
            yield return http.SendWebRequest();
            if (!pendingAuthentications.TryGetValue(request.ClientNetworkId, out uint current) ||
                current != generation || networkManager == null || !networkManager.IsListening ||
                networkManager.ShutdownInProgress || !networkManager.PendingClients.ContainsKey(request.ClientNetworkId))
                yield break;
            pendingAuthentications.Remove(request.ClientNetworkId);
            AuthenticatedProfile profile = null;
            if (http.result == UnityWebRequest.Result.Success)
            {
                try { 
                    profile = JsonUtility.FromJson<AuthenticatedProfile>(http.downloadHandler.text);
                }
                catch (Exception) { }
            }
            if (profile == null || string.IsNullOrWhiteSpace(profile.id) || (!string.IsNullOrEmpty(payload.userId) && payload.userId != profile.id))
            { 
                Reject(response, "AuthenticationFailed"); 
                yield break; 
            }
            payload.userId = profile.id;
            foreach (var entry in approvedPayloads)
            {
                if (entry.Key != request.ClientNetworkId && entry.Value.userId == profile.id)
                {
                    Reject(response, "DuplicateConnection");
                    yield break;
                }
            }
            RoomManager roomManager = RoomManager.Instance;
            if (roomManager == null)
            {
                Reject(response, "RoomManagerUnavailable");
                yield break;
            }
            if (!roomManager.ValidateConnectionIntent(payload, out string authorizationError))
            {
                Debug.LogWarning($"[AUTHORIZATION] Rejected | ClientId={request.ClientNetworkId} | RoomId={payload.roomId} | Reason={authorizationError}");

                Reject(response, authorizationError);
                yield break;
            }
            payload.accessToken = null;
            approvedPayloads[request.ClientNetworkId] = payload;
            Approve(request, response, payload);
        }

        private bool TryParsePayload(
            byte[] rawData,
            out ConnectionPayload payload)
        {
            payload = null;

            if (rawData == null || rawData.Length == 0)
                return false;

            try
            {
                string json = System.Text.Encoding.UTF8.GetString(rawData);
                payload = JsonUtility.FromJson<ConnectionPayload>(json);
                return payload != null;
            }
            catch
            {
                return false;
            }
        }
        public static string ResolveBackendBaseUrl(string serialized, string configuredBackend)
        {
            string candidate = string.IsNullOrWhiteSpace(configuredBackend) ? serialized : configuredBackend;
            candidate = candidate?.Trim();
            if (!System.Uri.TryCreate(candidate, System.UriKind.Absolute, out var uri) ||
                (uri.Scheme != "http" && uri.Scheme != "https") || !string.IsNullOrEmpty(uri.UserInfo) ||
                !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return null;
            return candidate.TrimEnd('/');
        }

        private string ValidatePayload(ConnectionPayload payload)
        {
            if (string.IsNullOrWhiteSpace(payload.playerId))
                return ConnectionRejectReasons.InvalidPlayerId;

            if (payload.protocolVersion != EXPECTED_PROTOCOL_VERSION)
                return ConnectionRejectReasons.ProtocolMismatch;

            return null;
        }

        private void Approve(
        NetworkManager.ConnectionApprovalRequest request,
        NetworkManager.ConnectionApprovalResponse response,
        ConnectionPayload payload)
        {
            response.Approved = true;
            response.CreatePlayerObject = false;
            response.Pending = false;

            RoomManager.ReconnectDiagnostic("AUTH_APPROVED", detail: $"ClientId={request.ClientNetworkId} | UserId={payload.userId} | Protocol={payload.protocolVersion} | CreatePlayerObject={response.CreatePlayerObject}");
            Debug.Log(
                $"[CONNECTION] Client approved. " +
                $"ClientId={request.ClientNetworkId}, " +
                $"PlayerId={payload.playerId}, " +
                $"ClientVersion={payload.clientVersion}, " +
                $"ProtocolVersion={payload.protocolVersion}"
            );
        }
        private void Reject(
            NetworkManager.ConnectionApprovalResponse response,
            string reason)
        {
            RoomManager.ReconnectDiagnostic("AUTH_REJECTED", detail: "Reason=" + reason);
            Debug.LogWarning(
                $"[CONNECTION] Client rejected. Reason={reason}"
            );
            response.Approved = false;
            response.CreatePlayerObject = false;
            response.Pending = false;
            response.Reason = reason; 
        }

        public bool TryGetApprovedPayload(
            ulong clientId,
            out ConnectionPayload payload)
        {
            return approvedPayloads.TryGetValue(
                clientId,
                out payload
            );
        }
        public void RemoveApprovedPayload(ulong clientId)
        {
            approvedPayloads.Remove(clientId);
        }

        private void OnClientConnected(ulong clientId)
        {
            Debug.Log($"[CONNECTION] Client connected. ClientId={clientId}");
        }

        private void OnClientDisconnected(ulong clientId)
        {
            pendingAuthentications.Remove(clientId);
            approvedPayloads.Remove(clientId);
            Debug.Log($"[CONNECTION] Client disconnected. ClientId={clientId}");
        }

        private void OnDestroy()
        {
            pendingAuthentications.Clear();
            StopAllCoroutines();
            if(networkManager == null)
                return;
            networkManager.OnClientConnectedCallback -= OnClientConnected;
            networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        }
    }
}
