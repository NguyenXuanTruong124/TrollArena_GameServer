using System;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class NetworkPlayerHealth : NetworkBehaviour
    {
        [SerializeField] private int maxHealth = 100;
        public int MaxHealth => maxHealth;
        public NetworkVariable<int> Health =
            new(
                100,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );
        public event Action<NetworkPlayerHealth> ServerDied;
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (IsServer) Health.Value = maxHealth;
        }

        public void ServerTakeDamage(int damage)
        {
            if (!IsServer || damage <= 0 || Health.Value == 0) return;
            int previousHealth = Health.Value;
            Health.Value = Mathf.Max(0, previousHealth - damage);
            if (previousHealth > 0 && Health.Value == 0)
            {
                ServerDied?.Invoke(this);
            }

        }
        public void ServerRestoreFullHealth()
        {
            if (!IsServer) return;

            Health.Value = MaxHealth;
        }

        public bool ServerHealth(int health)
        {
            if (!IsServer || !IsSpawned) return false;
            if (health <= 0 || Health.Value <= 0) return false;
            if ((maxHealth - Health.Value) <= health)
            {
                Health.Value = maxHealth;
            }
            else
            {
                Health.Value += health;
            }
            return true;
        }
    }
}