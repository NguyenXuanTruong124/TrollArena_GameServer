using TrollArena.Shared.Combat;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Item
{
    [RequireComponent(typeof(NetworkObject))]
    public class NetworkIceProjectile : NetworkBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float radius = 0.065f;
        [SerializeField] private float gravity = 5f;
        [SerializeField] private float lifetime = 3f;

        [Header("Ice Effect")]
        [SerializeField] private float slowMultiplier = 0.35f;
        [SerializeField] private float slowDuration = 5f;

        [Header("Collision")]
        [SerializeField] private LayerMask collisionMask = ~0;

        private readonly RaycastHit[] hits = new RaycastHit[32];

        private Vector3 velocity;
        private ulong shooterClientId;

        private float age;
        private bool initialized;

        public void ServerInitialize(
            ulong shooterId,
            Vector3 initialVelocity)
        {
            if (!IsServer) return;

            shooterClientId = shooterId;
            velocity = initialVelocity;
            age = 0f;
            initialized = true;
        }

        private void Update()
        {
            if (!IsServer) return;

            if (!initialized) return;

            SimulateProjectile(Time.deltaTime);
        }

        private void SimulateProjectile(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            Vector3 delta = velocity * deltaTime + Vector3.down * (0.5f * gravity * deltaTime * deltaTime);

            velocity += Vector3.down * gravity * deltaTime;

            float distance = delta.magnitude;

            if (distance > 0f)
            {
                int hitCount = Physics.SphereCastNonAlloc(transform.position, radius, delta / distance, hits, distance, collisionMask, QueryTriggerInteraction.Ignore);

                int nearestHitIndex = FindNearestValidHit(hitCount);

                if (nearestHitIndex >= 0)
                {
                    HandleHit(hits[nearestHitIndex]);
                    return;
                }
                transform.position += delta;
            }

            age += deltaTime;

            if (age >= lifetime)
            {
                ServerDespawn();
            }
        }

        private int FindNearestValidHit(int hitCount)
        {
            int nearestIndex = -1;
            float nearestDistance =
                float.PositiveInfinity;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = hits[i];

                if (hit.transform == null) continue;

                if (hit.transform == transform || hit.transform.IsChildOf(transform))
                {
                    continue;
                }

                NetworkObject hitNetworkObject = hit.collider.GetComponentInParent<NetworkObject>();

                if (hitNetworkObject != null && hitNetworkObject.OwnerClientId == shooterClientId)
                {
                    continue;
                }

                if (hit.distance < nearestDistance)
                {
                    nearestDistance = hit.distance;
                    nearestIndex = i;
                }
            }
            return nearestIndex;
        }

        private void HandleHit(RaycastHit hit)
        {
            if (!IsServer)
                return;

            transform.position = hit.point + hit.normal * radius;

            NetworkPlayerState targetState = hit.collider.GetComponentInParent<NetworkPlayerState>();

            if (targetState != null)
            {
                if (targetState.OwnerClientId !=
                    shooterClientId)
                {
                    targetState.ServerApplySlow(slowMultiplier, slowDuration);
                    if (CombatVfxNetwork.Instance != null)
                    {
                        CombatVfxNetwork.Instance.ServerPlayPlayerHit(
                            hit.point
                        );
                    }
                    else
                    {
                        Debug.LogWarning(
                            "[ICE PROJECTILE] CombatVfxNetwork is not spawned."
                        );
                    }

                    Debug.Log(
                        $"[ICE PROJECTILE] " +
                        $"Shooter={shooterClientId}, " +
                        $"Target={targetState.OwnerClientId}, " +
                        $"Slow={slowMultiplier}, " +
                        $"Duration={slowDuration}"
                    );
                }
            }

            ServerDespawn();
        }

        private void ServerDespawn()
        {
            if (!IsServer) return;

            if (!IsSpawned) return;

            NetworkObject.Despawn();
        }
    }
}