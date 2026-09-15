using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class NetworkPlayerMovement : NetworkBehaviour
    {
        private Vector2 serverMovementInput;
        public Vector2 ServerMovementInput => serverMovementInput;

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void SubmitMovementInputRpc(Vector2 input)
        {
            if(!IsServer) return;
            serverMovementInput = Vector2.ClampMagnitude(input, 1f);
        }
    }
}
