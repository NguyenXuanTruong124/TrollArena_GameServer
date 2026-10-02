using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class PlayerMovementSimulation : MonoBehaviour
    {
        [SerializeField] private float moveSpeed = 5f;
        [SerializeField] private float rotationSpeed = 12f;
        [SerializeField] private float gravity = -9.81f;
        [SerializeField] private float groundedVelocity = -2f;
        private CharacterController characterController;
        private float verticalVelocity;
        public float VerticalVelocity => verticalVelocity;

        private void Awake()
        {
            characterController = GetComponent<CharacterController>();
        }
        public void Simulate(Vector2 input, float deltaTime, float speedMultiplier = 1f)
        {
            if (characterController == null) return;
            Vector3 direction = new Vector3(input.x, 0f, input.y);
            if (direction.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(direction, Vector3.up);

                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * deltaTime);
            }
            if (characterController.isGrounded &&
                verticalVelocity < 0f)
            {
                verticalVelocity = groundedVelocity;
            }
            else
            {
                verticalVelocity += gravity * deltaTime;
            }
            Vector3 velocity = direction * moveSpeed * speedMultiplier;

            velocity.y = verticalVelocity;
            characterController.Move(velocity * deltaTime);
        }
    }
}
