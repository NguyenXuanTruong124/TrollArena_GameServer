using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Session
{
    public class ClientSessionSpawner : MonoBehaviour
    {
        private NetworkManager networkManager;
        [SerializeField] private NetworkObject clientSessionPrefab;
        private readonly Dictionary<ulong, NetworkObject> clientSessions = new();

        public void Initialize(NetworkManager networkManager)
        {
            this.networkManager = networkManager;
            networkManager.OnClientConnectedCallback += OnClientConnected;
            networkManager.OnClientDisconnectCallback += OnClientDisconnected;
        }

        private void OnClientConnected(ulong clientId)
        {
            if (!networkManager.IsServer) return;
            if (clientSessions.ContainsKey(clientId)) return;
            NetworkObject clientSession = Instantiate(clientSessionPrefab);
            clientSession.SpawnWithOwnership(clientId);
            clientSessions[clientId] = clientSession;
            TrollArena.Server.Room.RoomManager.ReconnectDiagnostic("SESSION_SPAWN", detail: $"ClientId={clientId} | SessionObjectId={clientSession.NetworkObjectId} | OwnerClientId={clientSession.OwnerClientId} | IsPlayerObject={clientSession.IsPlayerObject} | ObjectRole=SessionRoomChannelNotGameplayCharacter");
            Debug.Log(
                $"[CLIENT SESSION] Spawned. " +
                $"ClientId={clientId}, " +
                $"NetworkObjectId={clientSession.NetworkObjectId}, " +
                $"OwnerClientId={clientSession.OwnerClientId}"
            );
        }

        private void OnClientDisconnected(ulong clientId) 
        {
            if (!networkManager.IsServer) return;
            if (!clientSessions.TryGetValue(clientId, out NetworkObject clientSession))
            {
                return;
            }
            clientSessions.Remove(clientId);
            if (clientSession != null && clientSession.IsSpawned) 
            {
                clientSession.Despawn();
                Debug.Log(
                $"[CLIENT SESSION] DeSpawned. " +
                $"ClientId={clientId}, " +
                $"NetworkObjectId={clientSession.NetworkObjectId}, " +
                $"OwnerClientId={clientSession.OwnerClientId}"
            );
            }
            
        }
    }
}
