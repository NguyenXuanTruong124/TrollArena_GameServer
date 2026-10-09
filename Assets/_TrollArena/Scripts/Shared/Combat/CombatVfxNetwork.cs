using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Combat
{
    public class CombatVfxNetwork : NetworkBehaviour
    {
        public static CombatVfxNetwork Instance { get; private set; }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Instance = this;
        }

        public override void OnNetworkDespawn()
        {
            if (Instance == this)
                Instance = null;

            base.OnNetworkDespawn();
        }

        public void ServerPlayBombExplosion(Vector3 position)
        {
            if (!IsServer)
                return;

            BombExplosionRpc(position);
        }

        public void ServerPlayPlayerHit(Vector3 position)
        {
            if (!IsServer)
                return;

            PlayerHitRpc(position);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void BombExplosionRpc(Vector3 position)
        {
            Debug.Log($"[VFX RPC] Bomb explosion received at {position}");
            CombatVfxEvents.RaiseBombExplosion(position);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void PlayerHitRpc(Vector3 position)
        {
            Debug.Log($"[VFX RPC] Player hit received at {position}");
            CombatVfxEvents.RaisePlayerHit(position);
        }
    }
}