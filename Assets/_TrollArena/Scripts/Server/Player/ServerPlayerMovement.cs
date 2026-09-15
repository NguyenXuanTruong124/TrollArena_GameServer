using TrollArena.Server.Player;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

public class ServerPlayerMovement : NetworkBehaviour
{
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private float rotationSpeed = 12f;

    private NetworkPlayerMovement networkMovement;

    private void Awake()
    {
        networkMovement = GetComponent<NetworkPlayerMovement>();
    }

    private void FixedUpdate()
    {
        if(!IsServer || !IsSpawned) return;
        Vector2 input = networkMovement.ServerMovementInput;
        if(!MovementInputValidator.TryValidate(input, out Vector2 validatedInput)) return;

        Vector3 direction = new Vector3(validatedInput.x, 0f, validatedInput.y);
        if (direction.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction, Vector3.up);

            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.fixedDeltaTime);
        }

        transform.position += direction * moveSpeed * Time.fixedDeltaTime; ;
    }
}
