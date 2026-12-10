using TrollArena.Shared.Combat;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Item
{
    public class NetworkTrap : NetworkBehaviour
    {
        [Header("Snow Trap VFX")]
        [SerializeField] private GameObject snowHitVfxPrefab;
        [SerializeField] private float snowHitVfxLifetime = 2f;
        public NetworkVariable<ulong> ownerClientId =
            new(
                ulong.MaxValue,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );

        private ulong pendingOwnerClientId = ulong.MaxValue;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer)
                ownerClientId.Value = pendingOwnerClientId;
        }

        public void ServerInitialize(ulong ownerClientId)
        {
            // NGO initializes IsServer during spawn, not Instantiate.
            if (Unity.Netcode.NetworkManager.Singleton == null ||
                !Unity.Netcode.NetworkManager.Singleton.IsServer)
                return;

            pendingOwnerClientId = ownerClientId;
            if (IsSpawned && IsServer)
                this.ownerClientId.Value = ownerClientId;
        }
        public void ServerPlaySnowHit(Vector3 position)
        {
            if (!IsServer || !IsSpawned)
                return;

            PlaySnowHitRpc(position);
        }

        [Rpc(
            SendTo.ClientsAndHost,
            InvokePermission = RpcInvokePermission.Server
        )]
        private void PlaySnowHitRpc(Vector3 position)
        {
            CombatAudioEvents.RaiseTrapTriggered(position);
            CombatAudioEvents.RaisePlayerScream(position);
            if (snowHitVfxPrefab == null)
            {
                Debug.LogWarning("[SNOW TRAP] Snow Hit VFX not assigned.");
                return;
            }

            GameObject effect = Instantiate(
                snowHitVfxPrefab,
                position,
                Quaternion.identity
            );

            Destroy(effect, snowHitVfxLifetime);
        }
    }
}
