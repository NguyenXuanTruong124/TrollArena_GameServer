using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class NetworkPlayerMovement : NetworkBehaviour
    {
        private readonly Queue<MovementInputCommand> serverInputQueue = new();
        private uint lastProcessedInputSequence;
        private uint lastReceivedInputSequence;
        public event Action<ServerMovementState> ServerMovementStateReceived;
        public event Action<RemoteMovementSnapshot> RemoteMovementStateReceived;

        [Rpc(SendTo.Server, RequireOwnership = true, Delivery = RpcDelivery.Unreliable)]
        public void SubmitMovementInputRpc(
            Vector2 input,
            bool jumpPressed,
            bool sprintPressed,
            uint sequence)
        {
            if (!IsServer) return;

            if (!float.IsFinite(input.x) || !float.IsFinite(input.y)) return;
            if (sequence <= lastProcessedInputSequence) return;

            Vector2 validatedInput = Vector2.ClampMagnitude(input, 1f);

            MovementInputCommand command = new MovementInputCommand(
                    sequence,
                    validatedInput,
                    MovementConstants.TickDeltaTime,
                    jumpPressed,
                    sprintPressed
                );

            serverInputQueue.Enqueue(command);

            lastReceivedInputSequence = sequence;
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void ServerMovementStateResultRpc(
            ServerMovementState serverMovementState,
            RpcParams rpcParams = default)
        {
            ServerMovementStateReceived?.Invoke(serverMovementState);
        }

        [Rpc(SendTo.NotOwner, Delivery = RpcDelivery.Unreliable)]
        public void RemoteMovementStateRpc(RemoteMovementSnapshot snapshot)
        {
            if (IsOwner) return;

            RemoteMovementStateReceived?.Invoke(snapshot);
        }
        public bool TryDequeueServerInput(
            out MovementInputCommand command)
        {
            if (!IsServer)
            {
                command = null;
                return false;
            }

            if (serverInputQueue.Count == 0)
            {
                command = null;
                return false;
            }

            command = serverInputQueue.Dequeue();
            return true;
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                serverInputQueue.Clear();
                lastReceivedInputSequence = 0;
            }

            base.OnNetworkDespawn();
        }
    }
}
