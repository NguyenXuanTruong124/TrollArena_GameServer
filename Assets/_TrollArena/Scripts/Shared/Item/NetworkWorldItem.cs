using System;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Item
{
    [RequireComponent(typeof(NetworkObject))]
    public class NetworkWorldItem : NetworkBehaviour, INetworkObjectLifecycle
    {
        [SerializeField]
        private ItemType itemType;

        public ItemType ItemType => itemType;

        public bool IsNetworkSpawned => IsSpawned;

        public event Action Spawned;
        public event Action Despawned;
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            Spawned?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            Despawned?.Invoke();

            base.OnNetworkDespawn();
        }
    }
}