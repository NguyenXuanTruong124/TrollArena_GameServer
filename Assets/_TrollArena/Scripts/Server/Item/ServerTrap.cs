using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Item
{
    public class ServerTrap : MonoBehaviour
    {
        [SerializeField] private int damage = 10;
        [SerializeField] private float stunDuration = 5f;

        private NetworkObject networkObject;
        private ulong ownerClientId;
        private bool activated;

        private void Awake()
        {
            networkObject = GetComponent<NetworkObject>();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (NetworkManager.Singleton == null ||
                !NetworkManager.Singleton.IsServer)
            {
                return;
            }

            

            NetworkPlayerHealth health =
                other.GetComponentInParent<NetworkPlayerHealth>();

            if (health == null)
                return;

            // Không dính trap của chính mình
            if (health.OwnerClientId == ownerClientId)
                return;
            if (activated)
                return;
            activated = true;

            // Damage
            health.ServerTakeDamage(damage);

            // Freeze hoàn toàn
            NetworkPlayerState state =
                health.GetComponent<NetworkPlayerState>();

            if (state != null)
            {
                state.ServerApplyStun(stunDuration);
            }

            Debug.Log(
                $"[TRAP] Activated. " +
                $"Owner={ownerClientId}, " +
                $"Victim={health.OwnerClientId}, " +
                $"Freeze={stunDuration}s"
            );

            if (networkObject != null &&
                networkObject.IsSpawned)
            {
                networkObject.Despawn(true);
            }
        }
    }
}