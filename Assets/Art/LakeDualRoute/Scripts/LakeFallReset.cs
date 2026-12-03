using UnityEngine;

namespace Capstone.Environment
{
    [DisallowMultipleComponent]
    public sealed class LakeFallReset : MonoBehaviour
    {
        [SerializeField] private Transform safePoint;
        [SerializeField] private float upwardClearance = 0.15f;

        public void Configure(Transform point) => safePoint = point;

        private void OnTriggerEnter(Collider other)
        {
            if (safePoint == null)
                return;

            // The network fall zone also synchronizes the teleport with the owner.
            if (TryGetComponent<TrollArena.Shared.Player.FallRespawnZone>(out var zone) &&
                zone.isActiveAndEnabled &&
                other.GetComponentInParent<ServerPlayerMovement>() is { IsSpawned: true })
                return;

            CharacterController controller = other.GetComponentInParent<CharacterController>();
            Rigidbody body = other.attachedRigidbody;
            bool isPlayer = other.CompareTag("Player") || controller != null;
            if (!isPlayer)
                return;

            Vector3 destination = safePoint.position + Vector3.up * upwardClearance;
            if (controller != null)
            {
                controller.enabled = false;
                controller.transform.SetPositionAndRotation(destination, safePoint.rotation);
                controller.enabled = true;
            }
            else
            {
                other.transform.root.SetPositionAndRotation(destination, safePoint.rotation);
            }

            if (body != null)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }
    }
}
