using UnityEngine;
using Unity.Netcode;

namespace TrollArena.Shared.Player
{
    public class NetworkPlayer : NetworkBehaviour
    {
        public override void OnNetworkSpawn()
        {
            Debug.Log(
                $"[PLAYER] Network player spawned. " +
                $"OwnerClientId={OwnerClientId}, " +
                $"IsOwner={IsOwner}, " +
                $"IsServer={IsServer} "
            );
        }

        public override void OnNetworkDespawn()
        {
            Debug.Log(
                $"[PLAYER] Network player despawned. " +
                $"OwnerClientId={OwnerClientId}"
            );
        }
    }
}
