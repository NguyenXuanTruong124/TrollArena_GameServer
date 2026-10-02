using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class NetworkPlayerHealth : NetworkBehaviour
    {
        [SerializeField] private int maxHealth = 100;

        public NetworkVariable<int> Health =
            new(
                100,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (IsServer)
                Health.Value = maxHealth;
        }

        public void ServerTakeDamage(int damage)
        {
            if (!IsServer)
                return;

            if (damage <= 0)
                return;

            Health.Value =
                Mathf.Max(0, Health.Value - damage);

            Debug.Log(
                $"[HEALTH] Player={OwnerClientId}, " +
                $"Damage={damage}, " +
                $"Health={Health.Value}"
            );
        }
    }
}