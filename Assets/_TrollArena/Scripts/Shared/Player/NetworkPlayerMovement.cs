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
        private NetworkPlayerState playerState;
        private bool waitingForRespawnAck;
        private uint minimumAcceptedSequence;

        public event Action<Vector3, Quaternion> RespawnTeleportReceived;
        public event Action RespawnAcknowledged;
        public uint LastAcceptedInputSequence => lastProcessedInputSequence;
        public bool IsWaitingForRespawnAck => waitingForRespawnAck;
        private void Awake()
        {
            playerState = GetComponent<NetworkPlayerState>();
        }

        [Rpc(SendTo.Server, RequireOwnership = true, Delivery = RpcDelivery.Unreliable)]
        public void SubmitMovementInputRpc(
            Vector2 input,
            bool jumpPressed,
            bool sprintPressed,
            uint sequence)
        {
            if (!IsServer) return;
            if (waitingForRespawnAck) return;

            if (playerState == null || !playerState.IsAlive.Value) return;

            if (sequence <= minimumAcceptedSequence) return;

            if (sequence <= lastReceivedInputSequence) return;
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
            waitingForRespawnAck = false;
            minimumAcceptedSequence = 0;
            lastProcessedInputSequence = 0;
            base.OnNetworkDespawn();
        }

        public void ServerPrepareRespawn()
        {
            if (!IsServer) return;

            waitingForRespawnAck = true;
            serverInputQueue.Clear();
        }

        public void ServerRequestRespawnTeleport(
            Vector3 position,
            Quaternion rotation)
        {
            if (!IsServer) return;

            RespawnTeleportRpc(
                position,
                rotation,
                RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp)
            );
        }

        [Rpc(SendTo.SpecifiedInParams, Delivery = RpcDelivery.Reliable)]
        private void RespawnTeleportRpc(
            Vector3 position,
            Quaternion rotation,
            RpcParams rpcParams = default)
        {
            if (!IsOwner) return;

            RespawnTeleportReceived?.Invoke(position, rotation);
        }

        public void ClientConfirmRespawn(uint lastInputSequence)
        {
            if (!IsOwner || !IsSpawned) return;

            ConfirmRespawnRpc(lastInputSequence);
        }

        [Rpc(SendTo.Server, RequireOwnership = true,
             Delivery = RpcDelivery.Reliable)]
        private void ConfirmRespawnRpc(uint lastInputSequence)
        {
            if (!IsServer || !waitingForRespawnAck)
                return;

            minimumAcceptedSequence =
                Math.Max(lastReceivedInputSequence, lastInputSequence);

            lastReceivedInputSequence = minimumAcceptedSequence;
            lastProcessedInputSequence = minimumAcceptedSequence;

            serverInputQueue.Clear();
            waitingForRespawnAck = false;

            RespawnAcknowledged?.Invoke();
        }

        public void ServerMarkInputProcessed(uint sequence)
        {
            if (!IsServer) return;

            if (sequence > lastProcessedInputSequence)
                lastProcessedInputSequence = sequence;
        }
    }
}
