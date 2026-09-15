using UnityEngine;

namespace TrollArena.Server.Player
{
    public class MovementInputValidator
    {
        public static bool TryValidate(Vector2 input, out Vector2 validatedInput)
        {
            validatedInput = Vector2.zero;
            if(!IsFinite(input.x) || !IsFinite(input.y)) return false;
            validatedInput = Vector2.ClampMagnitude(input, 1f);
            return true;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
