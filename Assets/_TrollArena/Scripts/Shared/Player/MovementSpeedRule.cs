using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class MovementSpeedRule
    {
        public static void ApplyMovementSpeedRule(
            Vector2 movementInput,
            bool sprintRequested,
            bool isStunned,
            float stateSpeedMultiplier,
            bool hasStamina,
            out float finalSpeedMultiplier,
            out bool isSprinting)
        {
            finalSpeedMultiplier = 1f;
            isSprinting = false;
            bool isMoving = movementInput.sqrMagnitude > 0.001f;
            isSprinting = sprintRequested && isMoving && !isStunned && hasStamina;
            if (isStunned)
            {
                finalSpeedMultiplier = 0f;
                return;
            }
            finalSpeedMultiplier = stateSpeedMultiplier;
            if (isSprinting)
            {
                finalSpeedMultiplier *= 1.5f; 
            }
        }
    }
}
