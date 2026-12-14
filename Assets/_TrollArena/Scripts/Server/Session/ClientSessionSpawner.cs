using System.Collections.Generic;
using TrollArena.Server.Room;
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
            clientSession.CheckObjectVisibility = observerClientId => observerClientId == clientId;
            clientSession.SpawnWithObservers = true;
            clientSession.SpawnWithOwnership(clientId);
            clientSessions[clientId] = clientSession;
            RoomManager.ReconnectDiagnostic("SESSION_SPAWN", detail: $"ClientId={clientId} | SessionObjectId={clientSession.NetworkObjectId} | OwnerClientId={clientSession.OwnerClientId} | IsPlayerObject={clientSession.IsPlayerObject} | ObjectRole=SessionRoomChannelNotGameplayCharacter");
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
