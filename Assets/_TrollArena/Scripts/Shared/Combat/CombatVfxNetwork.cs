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

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void BombExplosionRpc(Vector3 position)
        {
            Debug.Log($"[VFX RPC] Bomb explosion received at {position}");
            CombatVfxEvents.RaiseBombExplosion(position);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayerHitRpc(Vector3 position)
        {
            Debug.Log($"[VFX RPC] Player hit received at {position}");
            CombatVfxEvents.RaisePlayerHit(position);
        }

        public void ServerPlayGunFire(Vector3 position)
        {
            if (!IsServer)
                return;

            GunFireRpc(position);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void GunFireRpc(Vector3 position)
        {
            CombatAudioEvents.RaiseGunFire(position);
        }

        public void ServerPlayPlayerDeath(Vector3 position)
        {
            if (!IsServer)
                return;

            PlayerDeathRpc(position);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayerDeathRpc(Vector3 position)
        {
            CombatAudioEvents.RaisePlayerDeath(position);
        }
        public void ServerPlayBananaSlip(ulong playerNetworkObjectId)
        {
            if (!IsServer || !IsSpawned)
                return;

            BananaSlipRpc(playerNetworkObjectId);
        }

        [Rpc(
    SendTo.ClientsAndHost,
    InvokePermission = RpcInvokePermission.Server
)]
        private void BananaSlipRpc(ulong playerNetworkObjectId)
        {
            CombatVfxEvents.RaiseBananaSlip(playerNetworkObjectId);
        }
        public void ServerPlayGloveHit(
    ulong targetNetworkObjectId,
    Vector3 impactPosition)
        {
            if (!IsServer || !IsSpawned)
                return;

            GloveHitRpc(targetNetworkObjectId, impactPosition);
        }

        [Rpc(
            SendTo.ClientsAndHost,
            InvokePermission = RpcInvokePermission.Server
        )]
        private void GloveHitRpc(
            ulong targetNetworkObjectId,
            Vector3 impactPosition)
        {
            CombatVfxEvents.RaiseGloveHit(
                targetNetworkObjectId,
                impactPosition
            );
        }
    }
}