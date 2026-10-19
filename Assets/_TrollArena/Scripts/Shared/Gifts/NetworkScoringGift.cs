using System;
using Unity.Netcode;

namespace TrollArena.Shared.Gift
{
    public class NetworkScoringGift : NetworkBehaviour, INetworkObjectLifecycle
    {
        public NetworkVariable<int> GiftInstanceId = new NetworkVariable<int>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<ScoringGiftType> GiftType = new NetworkVariable<ScoringGiftType>(ScoringGiftType.NONE, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<int> Weight = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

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
