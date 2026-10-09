
using System;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    [RequireComponent(typeof(NetworkPlayerHealth))]
    [RequireComponent(typeof(NetworkPlayerState))]
    public class NetworkPlayerDeath : NetworkBehaviour
    {
        private NetworkPlayerHealth health;
        private NetworkPlayerState playerState;
        public event Action<ulong> ServerPlayerDied;

        private void Awake()
        {
            health = GetComponent<NetworkPlayerHealth>();
            playerState = GetComponent<NetworkPlayerState>();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (IsServer) health.ServerDied += HandleServerDied;
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) health.ServerDied -= HandleServerDied;

            base.OnNetworkDespawn();
        }

        private void HandleServerDied(NetworkPlayerHealth deadPlayer)
        {
            if (!IsServer || !playerState.IsAlive.Value) return;

            playerState.IsAlive.Value = false;
            ServerPlayerDied?.Invoke(OwnerClientId);
            Debug.Log(
                $"[PLAYER DEATH] ClientId={OwnerClientId} died."
            );
        }
    }
}