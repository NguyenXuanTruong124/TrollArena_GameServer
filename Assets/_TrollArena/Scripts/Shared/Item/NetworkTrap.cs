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

        public void ServerInitialize(ulong ownerClientId)
        {
            if (!IsServer)
                return;

            this.ownerClientId.Value = ownerClientId;
        }
    }
}