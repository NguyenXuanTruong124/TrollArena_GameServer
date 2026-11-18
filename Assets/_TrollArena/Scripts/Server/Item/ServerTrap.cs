
using TrollArena.Shared.Item;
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
            NetworkPlayerHealth health = other.GetComponentInParent<NetworkPlayerHealth>();

            if (health == null)
                return;

            if (health.OwnerClientId == trap.ownerClientId.Value) return;
            if (activated) return;
            activated = true;
            Vector3 hitPosition = health.transform.position;

            trap.ServerPlaySnowHit(hitPosition);
            health.ServerTakeDamage(damage);

            NetworkPlayerState state = health.GetComponent<NetworkPlayerState>();

            if (state != null)
            {
                state.ServerApplyStun(stunDuration);
            }

            if (networkObject != null &&
                networkObject.IsSpawned)
            {
                Destroy(networkObject.gameObject, 0.2f);
            }
        }
    }
}
