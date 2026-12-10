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

        [Header("Knockback")]
        private bool isKnockback;
        private Vector3 knockbackDirection;
        private float knockbackSpeed;
        private float knockbackRemainingTime;
        [SerializeField] private float knockbackUpwardVelocity = 27f;
        public bool IsKnockback => isKnockback;

        private CharacterController characterController;

        private float verticalVelocity;

        public float VerticalVelocity => verticalVelocity;

        public bool IsGrounded => characterController != null && characterController.isGrounded;
        public Vector2 LastMovementInput { get; private set; }

        [Header("Slipping")]
        private bool isSlipping;
        private Vector3 slipDirection;
        private float slipSpeed;
        private float slipRemainingTime;
        public bool IsSlipping => isSlipping;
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
            if (characterController == null || isSlipping || isKnockback) return;
            if (isSlipping)
            {
                float step = Mathf.Min(deltaTime, slipRemainingTime);

                Vector3 movement = slipDirection * slipSpeed;

                movement.y = groundedVelocity;

                characterController.Move(movement * step);

                slipRemainingTime -= step;

                if (slipRemainingTime <= 0f) StopSlip();

                return;
            }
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

        public void BeginSlip(
            Vector3 direction,
            float distance,
            float duration)
        {
            direction.y = 0f;

            if (direction.sqrMagnitude < 0.001f)
                direction = transform.forward;

            slipDirection = direction.normalized;
            slipRemainingTime = Mathf.Max(0.01f, duration);
            slipSpeed = Mathf.Max(0f, distance) / slipRemainingTime;

            isSlipping = true;
        }

        public void BeginKnockback(
            Vector3 direction,
            float distance,
            float duration)
        {
            direction.y = 0f;

            if (direction.sqrMagnitude < 0.001f) direction = transform.forward;
            direction.y = 0f;
            knockbackDirection = direction.normalized;

            knockbackRemainingTime = Mathf.Max(0.01f, duration);

            knockbackSpeed = Mathf.Max(0f, distance) / knockbackRemainingTime;
            verticalVelocity = knockbackUpwardVelocity;
            isKnockback = true;

            LastMovementInput = Vector2.zero;
        }

        public void SimulateSlip(float deltaTime)
        {
            if (!isSlipping || characterController == null)
                return;

            float step = Mathf.Min(deltaTime, slipRemainingTime);

            if (characterController.isGrounded && verticalVelocity < 0f)
            {
                verticalVelocity = groundedVelocity;
            }
            else if (!characterController.isGrounded)
            {
                verticalVelocity += gravity * step;
            }

            Vector3 velocity =
                slipDirection * slipSpeed +
                Vector3.up * verticalVelocity;

            characterController.Move(velocity * step);

            slipRemainingTime -= step;

            if (slipRemainingTime <= 0f)
                StopSlip();
        }

        public void SimulateKnockback(float deltaTime)
        {
            if (!isKnockback || characterController == null)
                return;

            float step = Mathf.Min(deltaTime, knockbackRemainingTime);

            verticalVelocity += gravity * step;

            Vector3 velocity =
                knockbackDirection * knockbackSpeed +
                Vector3.up * verticalVelocity;

            CollisionFlags collision =
                characterController.Move(velocity * step);

            if ((collision & CollisionFlags.Above) != 0 &&
                verticalVelocity > 0f)
            {
                verticalVelocity = 0f;
            }

            if ((collision & CollisionFlags.Below) != 0 &&
                verticalVelocity < 0f)
            {
                verticalVelocity = groundedVelocity;
            }

            knockbackRemainingTime -= step;

            if (knockbackRemainingTime <= 0f)
                StopKnockback();
        }

        public void StopSlip()
        {
            isSlipping = false;
            slipRemainingTime = 0f;
            slipSpeed = 0f;
        }

        public void StopKnockback()
        {
            isKnockback = false;
            knockbackRemainingTime = 0f;
            knockbackSpeed = 0f;
        }

    }
}