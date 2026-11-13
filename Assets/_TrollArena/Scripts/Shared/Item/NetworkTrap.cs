using Unity.Netcode;

namespace TrollArena.Shared.Item
{
    public class NetworkTrap : NetworkBehaviour
    {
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
    }
}
