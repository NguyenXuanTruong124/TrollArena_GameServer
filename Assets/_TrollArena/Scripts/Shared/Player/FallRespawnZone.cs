using UnityEngine;

namespace TrollArena.Shared.Player
{
    // Marks an existing trigger volume (e.g. World_OutOfBounds_Trigger) as a fall zone.
    // A player entering it starts the PlayerFallRespawn sequence.
    [DisallowMultipleComponent]
    public class FallRespawnZone : MonoBehaviour
    {
        [Tooltip("Optional. When empty the player's default spawn point is used.")]
        [SerializeField] private Transform respawnPoint;

        public Transform RespawnPoint => respawnPoint;
    }
}
