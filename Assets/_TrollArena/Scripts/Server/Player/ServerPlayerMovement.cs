using TrollArena.Server.Player;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

public class ServerPlayerMovement : NetworkBehaviour
{
    [SerializeField] private float moveSpeed = 5f;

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
           
        transform.position += direction * moveSpeed * Time.fixedDeltaTime; ;
    }
}
