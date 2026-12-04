
using System;
using TrollArena.Shared.Combat;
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
            var participant = TrollArena.Server.Room.RoomManager.Instance?.ResolveCharacter(NetworkObject);
            ServerPlayerDied?.Invoke(participant != null ? participant.GameplayClientId : OwnerClientId);
            Vector3 deathPosition = transform.position;
            CombatVfxNetwork.Instance?.ServerPlayPlayerDeath(deathPosition);
        }
    }
}
