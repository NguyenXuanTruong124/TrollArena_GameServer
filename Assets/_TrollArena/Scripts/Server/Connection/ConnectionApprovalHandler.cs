using TrollArena.Shared.Network;
using Unity.Netcode;
using UnityEngine;
using System.Collections.Generic;

namespace TrollArena.Server.Connection
{
    public class ConnectionApprovalHandler : MonoBehaviour
    {
        private const string EXPECTED_PROTOCOL_VERSION = "1.0.0";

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
            Debug.Log($"[CONNECTION] Client disconnected. ClientId={clientId}");
        }

        private void OnDestroy()
        {
            if(networkManager == null)
                return;
            networkManager.OnClientConnectedCallback -= OnClientConnected;
            networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        }
    }
}
