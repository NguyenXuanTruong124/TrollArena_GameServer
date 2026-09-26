using TrollArena.Server.Player;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

public class ServerPlayerMovement : NetworkBehaviour
{
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private float rotationSpeed = 12f;
    [SerializeField] private float gravity = -9.81f;
    [SerializeField] private float groundedVelocity = -2f;
    [SerializeField] private bool serverAuthoritativeMovement = false;

    private NetworkPlayerMovement networkMovement;
    private CharacterController characterController;

    private float verticalVelocity;

    private void Awake()
    {
        networkMovement = GetComponent<NetworkPlayerMovement>();
        characterController = GetComponent<CharacterController>();
    }

    private void FixedUpdate()
    {
        if (!serverAuthoritativeMovement) return;

        if (!IsServer || !IsSpawned) return;
        if (networkMovement == null) return;
        if (characterController == null) return;
        Vector2 input = networkMovement.ServerMovementInput;
        if (!MovementInputValidator.TryValidate(input, out Vector2 validatedInput)) return;

        Vector3 direction = new Vector3(validatedInput.x, 0f, validatedInput.y);
        if (direction.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction, Vector3.up);

            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.fixedDeltaTime);
        }
        if (characterController.isGrounded &&
            verticalVelocity < 0f)
        {
            verticalVelocity = groundedVelocity;
        }
        else
        {
            verticalVelocity += gravity * Time.fixedDeltaTime;
        }
        Vector3 velocity =
            direction * moveSpeed;

        velocity.y = verticalVelocity;
        characterController.Move(
            velocity * Time.fixedDeltaTime
        );
    }
}
