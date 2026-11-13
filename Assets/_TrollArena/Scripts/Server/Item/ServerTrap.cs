using TrollArena.Shared.Player;
using Unity.Netcode;
using TrollArena.Shared.Item;
using UnityEngine;

namespace TrollArena.Server.Item
{
    public class ServerTrap : MonoBehaviour
    {
        [SerializeField] private int damage = 10;
        [SerializeField] private float stunDuration = 5f;

        private NetworkObject networkObject;
        private NetworkTrap trap;
        private bool activated;

        private void Awake()
        {
            networkObject = GetComponent<NetworkObject>();
            trap = GetComponent<NetworkTrap>();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (NetworkManager.Singleton == null ||
                !NetworkManager.Singleton.IsServer ||
                networkObject == null || !networkObject.IsSpawned ||
                trap == null || trap.ownerClientId.Value == ulong.MaxValue)
            {
                return;
            }

            

            NetworkPlayerHealth health =
                other.GetComponentInParent<NetworkPlayerHealth>();

            if (health == null)
                return;

            // Không dính trap của chính mình
            if (health.OwnerClientId == trap.ownerClientId.Value)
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
                $"Owner={trap.ownerClientId.Value}, " +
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
