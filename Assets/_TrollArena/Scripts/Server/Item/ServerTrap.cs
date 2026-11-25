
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
            Collider col = GetComponent<Collider>();
            Debug.Log(
        $"[TRAP AWAKE] Name={gameObject.name} | " +
        $"Position={transform.position} | " +
        $"Collider={col != null} | " +
        $"IsTrigger={col?.isTrigger} | " +
        $"Enabled={col?.enabled} | " +
        $"Layer={LayerMask.LayerToName(gameObject.layer)} | " +
        $"Rigidbody={GetComponent<Rigidbody>() != null}"
    );
        }

        private void OnTriggerEnter(Collider other)
        {
            Debug.Log($"[TRAP] Trigger entered: {other.name}");
            if (NetworkManager.Singleton == null ||
                !NetworkManager.Singleton.IsServer ||
                networkObject == null || !networkObject.IsSpawned ||
                trap == null || trap.ownerClientId.Value == ulong.MaxValue)
            {
                Debug.LogWarning("[TRAP] Not running on server.");
                return;
            }
            NetworkPlayerHealth health = other.GetComponentInParent<NetworkPlayerHealth>();

            if (health == null)
            {
                Debug.LogWarning("[TRAP] NetworkPlayerHealth not found.");
                return;
            }
            Debug.Log(
        $"[TRAP] Owner={trap.ownerClientId.Value}, " +
        $"Target={health.OwnerClientId}"
    );
            if (health.OwnerClientId == trap.ownerClientId.Value)
            {
                Debug.Log("[TRAP] Ignored trap owner.");
                return;
            }
            if (activated)
            {
                Debug.Log("[TRAP] Already activated.");
                return; 
            }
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
