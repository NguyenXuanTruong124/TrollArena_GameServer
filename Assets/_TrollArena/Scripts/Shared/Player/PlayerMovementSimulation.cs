using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class PlayerMovementSimulation : MonoBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float moveSpeed = 5f;
        [SerializeField] private float rotationSpeed = 12f;

        [Header("Vertical Movement")]
        [SerializeField] private float gravity = -20f;
        [SerializeField] private float groundedVelocity = -2f;
        [SerializeField] private float jumpVelocity = 7f;

        private CharacterController characterController;

        private float verticalVelocity;

        public float VerticalVelocity => verticalVelocity;

        public bool IsGrounded => characterController != null && characterController.isGrounded;
        public Vector2 LastMovementInput { get; private set; }
        private void Awake()
        {
            characterController = GetComponent<CharacterController>();
        }

        public void Simulate(
            Vector2 input,
            float deltaTime,
            float speedMultiplier = 1f,
            bool jumpPressed = false)
        {
            if (characterController == null) return;
            LastMovementInput = input;
            Vector3 direction = new Vector3(input.x, 0f, input.y);

            if (direction.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(direction, Vector3.up);

                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * deltaTime);
            }

            bool grounded = characterController.isGrounded;

            if (grounded && verticalVelocity < 0f)
            {
                verticalVelocity = groundedVelocity;
            }

            if (jumpPressed && grounded)
            {
                verticalVelocity = jumpVelocity;
            }
            else if (!grounded)
            {
                verticalVelocity += gravity * deltaTime;
            }

            Vector3 velocity = direction * moveSpeed * speedMultiplier;

            velocity.y = verticalVelocity;

            characterController.Move(velocity * deltaTime);
        }

        public void ApplyState(
            Vector3 position,
            Quaternion rotation,
            float authoritativeVerticalVelocity)
        {
            if (characterController == null) return;

            characterController.enabled = false;

            transform.SetPositionAndRotation(position, rotation);

            characterController.enabled = true;

            verticalVelocity = authoritativeVerticalVelocity;
        }
    }
}