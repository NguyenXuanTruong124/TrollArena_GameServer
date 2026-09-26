using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class NetworkPlayerMovement : NetworkBehaviour
    {
        private Vector2 serverMovementInput;
        private float lastInputReceivedTime;
        private bool isSpawnInitialized;
        private const float InputTimeout = 0.25f;

        [Rpc(SendTo.Server, RequireOwnership = true, Delivery = RpcDelivery.Unreliable)]
        public void SubmitMovementInputRpc(Vector2 input)
        {
            if (!IsServer) return;

            if (!float.IsFinite(input.x) ||
                !float.IsFinite(input.y))
            {
                return;
            }

            serverMovementInput = Vector2.ClampMagnitude(input, 1f);

            lastInputReceivedTime = Time.time;
        }

        public Vector2 ServerMovementInput
        {
            get
            {
                if (!IsServer)
                    return Vector2.zero;

                if (Time.time - lastInputReceivedTime > InputTimeout)
                    return Vector2.zero;

                return serverMovementInput;
            }
        }

        [Rpc(SendTo.Owner)]
        public void InitializeSpawnRpc(
    Vector3 position,
    Quaternion rotation)
        {
            if (!IsOwner) return;

            CharacterController controller =
                GetComponent<CharacterController>();

            if (controller != null)
            {
                controller.enabled = false;
            }

            transform.SetPositionAndRotation(
                position,
                rotation
            );

            if (controller != null)
            {
                controller.enabled = true;
            }
            isSpawnInitialized = true;
            Debug.Log(
                $"[PLAYER SPAWN] Owner initialized at {position}"
            );
        }
    }
}
