
using TrollArena.Shared.Item;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Item
{
    public class ServerBananaTrapHandler : MonoBehaviour
    {
        private NetworkBananaTrap bananaTrap;
        private bool isTriggered;

        private void Awake()
        {
            bananaTrap = GetComponent<NetworkBananaTrap>();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (bananaTrap == null ||
                !bananaTrap.IsServer ||
                !bananaTrap.IsSpawned ||
                isTriggered)
                return;

            ServerPlayerMovement movement = other.GetComponentInParent<ServerPlayerMovement>();

            if (movement == null) return;

            NetworkPlayerState playerState = movement.GetComponent<NetworkPlayerState>();

            if (playerState == null ||
                !playerState.IsAlive.Value ||
                playerState.IsInForcedMovement ||
                playerState.IsShieldActive.Value)
                return;

            if (movement.OwnerClientId ==
                bananaTrap.ownerClientId.Value)
                return;

            Vector3 direction = movement.transform.forward;

            movement.ServerApplyBananaSlip(
                direction,
                bananaTrap.SlipDistance,
                bananaTrap.SlipDuration
            );

            isTriggered = true;
            bananaTrap.NetworkObject.Despawn(true);
        }
    }
}
