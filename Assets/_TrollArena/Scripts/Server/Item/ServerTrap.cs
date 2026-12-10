using TrollArena.Shared.Item;
using TrollArena.Shared.Player;
using UnityEngine;

namespace TrollArena.Server.Item
{
    [RequireComponent(typeof(BoxCollider), typeof(NetworkTrap))]
    public class ServerTrap : MonoBehaviour
    {
        [SerializeField] private int damage = 10;
        [SerializeField] private float stunDuration = 5f;

        private NetworkTrap trap;
        private BoxCollider trigger;
        private bool activated;
        private TrollArena.Server.Room.RoomPlayer creator;
        private Collider[] overlaps = new Collider[8];

        private void Awake()
        {
            trap = GetComponent<NetworkTrap>();
            trigger = GetComponent<BoxCollider>();
        }

        private bool IsArmed => !activated && trap.IsSpawned && trap.IsServer &&
            trap.ownerClientId.Value != ulong.MaxValue;

        private void OnTriggerEnter(Collider other)
        {
            if (IsArmed)
                TryActivate(other);
        }

        private void FixedUpdate()
        {
            if (!IsArmed)
                return;

            // Check the authored volume even if the physics engine missed the entry event.
            Vector3 center = transform.TransformPoint(trigger.center);
            Vector3 halfSize = Vector3.Scale(trigger.size, transform.lossyScale) * 0.5f;
            Quaternion rotation = transform.rotation;
            int count = Physics.OverlapBoxNonAlloc(center, halfSize, overlaps, rotation,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            while (count == overlaps.Length)
            {
                System.Array.Resize(ref overlaps, overlaps.Length * 2);
                count = Physics.OverlapBoxNonAlloc(center, halfSize, overlaps, rotation,
                    Physics.AllLayers, QueryTriggerInteraction.Ignore);
            }

            for (int i = 0; i < count; i++)
                if (TryActivate(overlaps[i]))
                    break;
        }

        private bool TryActivate(Collider other)
        {
            var health = other.GetComponentInParent<NetworkPlayerHealth>();
            var rooms = TrollArena.Server.Room.RoomManager.Instance;
            if (creator == null) rooms?.TryResolveParticipant(trap.ownerClientId.Value, out _, out creator);
            if (health == null || !health.IsSpawned ||
                (rooms != null ? rooms.IsCreator(health.NetworkObject, creator, trap.ownerClientId.Value) : health.OwnerClientId == trap.ownerClientId.Value) ||
                health.Health.Value <= 0)
                return false;

            activated = true;
            Vector3 position = health.transform.position;
            Debug.Log($"[TRAP] Hit owner={trap.ownerClientId.Value} target={health.OwnerClientId} " +
                      $"trap={transform.position:F2} player={position:F2}");
            trap.ServerPlaySnowHit(position);
            health.ServerTakeDamage(damage);
            health.GetComponent<NetworkPlayerState>()?.ServerApplyStun(stunDuration);
            Destroy(gameObject, 0.2f);
            return true;
        }
    }
}
