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

        Vector3 direction = new Vector3(input.x, 0f, input.y);

        transform.position += direction * moveSpeed * Time.fixedDeltaTime;
    }
}
