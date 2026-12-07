
using TrollArena.Shared.Combat;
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
        private TrollArena.Server.Room.RoomPlayer creator;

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
                !playerState.IsSpawned ||
                !playerState.IsAlive.Value ||
                playerState.IsInForcedMovement ||
                playerState.IsShieldActive.Value)
                return;

            var rooms = TrollArena.Server.Room.RoomManager.Instance;
            if (creator == null) rooms?.TryResolveParticipant(bananaTrap.ownerClientId.Value, out _, out creator);
            if (rooms != null ? rooms.IsCreator(movement.NetworkObject, creator, bananaTrap.ownerClientId.Value) :
                movement.OwnerClientId == bananaTrap.ownerClientId.Value)
                return;

            Vector3 direction = movement.transform.forward;

            movement.ServerApplyBananaSlip(
                direction,
                bananaTrap.SlipDistance,
                bananaTrap.SlipDuration
            );

            isTriggered = true;
            Vector3 playerPosition = movement.transform.position;
            NetworkCombatAudio audio = movement.GetComponent<NetworkCombatAudio>();
            if (audio != null)
            {
                audio.ServerPlaySound(CombatSoundType.BananaSlip, playerPosition);
                audio.ServerPlaySound(CombatSoundType.PlayerScream, playerPosition);
            }
            else
            {
                Debug.LogWarning(
                    "[BANANA] NetworkCombatAudio missing on player."
                );
            }

            CombatVfxNetwork.Instance?.ServerPlayBananaSlip(playerState.NetworkObjectId);
            bananaTrap.NetworkObject.Despawn(true);
        }
    }
}
