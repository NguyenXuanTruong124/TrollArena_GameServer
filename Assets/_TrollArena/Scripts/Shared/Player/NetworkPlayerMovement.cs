using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class NetworkPlayerMovement : NetworkBehaviour
    {
        private const int MaxPendingServerInputs = 16;
        private const uint MaxFutureSequenceLead = 32;
        private const float RejectionLogInterval = 2f;

        private readonly Queue<MovementInputCommand> serverInputQueue = new();
        private uint lastProcessedInputSequence;
        private uint lastReceivedInputSequence;
        private float nextRejectionLogTime;
        private int suppressedRejectionCount;
        public event Action<ServerMovementState> ServerMovementStateReceived;
        public event Action<RemoteMovementSnapshot> RemoteMovementStateReceived;
        private NetworkPlayerState playerState;
        private bool waitingForRespawnAck;
        private bool connectionInputSuspended;
        private string diagnosticRejectionKey;
        private uint? diagnosticAcceptedGeneration;
        private bool diagnosticInputReleased;
        private ulong diagnosticSender;
        private uint diagnosticSequence;
        private uint diagnosticEpoch;
        private void DiagnosticMovement(string reason, bool accepted = false)
        {
            var participant = TrollArena.Server.Room.RoomManager.Instance?.ResolveCharacter(NetworkObject);
            if (accepted)
            {
                if (!diagnosticInputReleased || participant == null || diagnosticAcceptedGeneration == participant.ConnectionGeneration) return;
                diagnosticAcceptedGeneration = participant.ConnectionGeneration;
            }
            else
            {
                string key = $"{participant?.ConnectionGeneration}:{reason}";
                if (key == diagnosticRejectionKey) return;
                diagnosticRejectionKey = key;
            }
            TrollArena.Server.Room.RoomManager.ReconnectDiagnostic(accepted ? "FIRST_MOVEMENT_ACCEPTED" : "MOVEMENT_REJECTED", participant,
                $"Reason={reason} | CharacterObjectId={NetworkObjectId} | ActualSender={diagnosticSender} | OwnerClientId={OwnerClientId} | Sequence={diagnosticSequence} | Epoch={diagnosticEpoch}/{movementEpoch} | LastReceived={lastReceivedInputSequence} | LastProcessed={lastProcessedInputSequence} | SequenceFloor={minimumAcceptedSequence} | Pending={serverInputQueue.Count} | Alive={playerState?.IsAlive.Value} | RespawnAckPending={waitingForRespawnAck} | ForcedMovementLocked={forcedMovementLocked}");
        }
        private string DiagnosticAuthorizationFailure(ulong sender)
        {
            if (!IsSpawned || NetworkManager == null) return "NetworkOrCharacterNotReady";
            if (connectionInputSuspended) return "ConnectionInputSuspended";
            if (OwnerClientId != sender) return "NotCurrentOwner";
            if (!NetworkManager.ConnectedClients.ContainsKey(sender)) return "InvalidSender";
            var participant = TrollArena.Server.Room.RoomManager.Instance?.ResolveCharacter(NetworkObject);
            if (participant == null) return "MissingParticipantMapping";
            if (!participant.IsConnected) return "ParticipantNotConnected";
            if (participant.ClientId != sender) return "ParticipantClientMismatch";
            return "OtherAuthorizationFailure";
        }
        public bool ConnectionInputSuspended => connectionInputSuspended;
        public bool ServerCanAcceptGameplayInput(ulong sender)
        {
            if (!IsServer || !IsSpawned || connectionInputSuspended || NetworkManager == null ||
                OwnerClientId != sender || !NetworkManager.ConnectedClients.ContainsKey(sender)) return false;
            var participant = TrollArena.Server.Room.RoomManager.Instance?.ResolveCharacter(NetworkObject);
            return participant != null && participant.IsConnected && participant.ClientId == sender;
        }
        private uint respawnEpoch;
        private uint clientRespawnEpoch;
        public uint RespawnEpoch => respawnEpoch;
        public double LastRemoteSnapshotTime { get; private set; }
        public RemoteMovementSnapshot LastRemoteSnapshot { get; private set; }
        public void ClientPrepareReconnect(uint epoch, uint forcedEpoch, bool forcedLocked)
        {
            if (!IsClient || IsServer) return;
            clientRespawnEpoch = epoch;
            movementEpoch = forcedEpoch;
            forcedMovementLocked = forcedLocked;
            serverInputQueue.Clear();
        }
        public void ServerSuspendConnectionInput()
        {
            if (!IsServer) return;
            connectionInputSuspended = true;
            serverInputQueue.Clear();
            lastProcessedInputSequence = lastReceivedInputSequence = minimumAcceptedSequence = 0;
            if (playerState != null && !playerState.IsInForcedMovement && forcedMovementEndSent)
            { forcedMovementLocked = false; forcedMovementEndSent = false; }
        }
        public void ServerResumeConnectionInput() { if (IsServer) { connectionInputSuspended = false; diagnosticInputReleased = true; } }
        public void ServerReplayReconnectMovement(Vector3 position, Quaternion rotation, float verticalVelocity)
        {
            if (!IsServer || !HasConnectedOwner) return;
            if (waitingForRespawnAck) ServerRequestRespawnTeleport(position, rotation);
            if (forcedMovementLocked)
            {
                ForcedMovementBeginRpc(movementEpoch, RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));
                if (forcedMovementEndSent) ForcedMovementEndRpc(movementEpoch, position, rotation, verticalVelocity,
                    RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));
            }
        }
        public void ServerCompleteOfflineRespawn()
        {
            if (!IsServer) return;
            respawnEpoch++;
            waitingForRespawnAck = false;
            serverInputQueue.Clear();
        }
        private bool HasConnectedOwner => NetworkManager != null && NetworkManager.IsServer &&
            NetworkManager.ConnectedClients.ContainsKey(OwnerClientId);
        private uint minimumAcceptedSequence;
        private bool forcedMovementLocked;
        private bool forcedMovementEndSent;
        private uint movementEpoch;
        public bool IsForcedMovementLocked => forcedMovementLocked;
        public uint MovementEpoch => movementEpoch;
        public event Action<uint> ForcedMovementStarted;
        public event Action<uint, Vector3, Quaternion, float> ForcedMovementEnded;
        public event Action<Vector3, Quaternion> RespawnTeleportReceived;
        public event Action RespawnAcknowledged;
        public uint LastAcceptedInputSequence => lastProcessedInputSequence;
        public bool IsWaitingForRespawnAck => waitingForRespawnAck;
        public event Action ForcedMovementReleased;
        private void Awake()
        {
            playerState = GetComponent<NetworkPlayerState>();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            Debug.Log(
                $"[MOVEMENT SPAWN] " +
                $"IsServer={IsServer}, " +
                $"IsOwner={IsOwner}, " +
                $"ClientId={OwnerClientId}, " +
                $"Position={transform.position}"
            );
        }

        // Each command represents one simulation tick. Losing or reordering
        // commands would advance prediction farther than the server.
        [Rpc(SendTo.Server, RequireOwnership = true, Delivery = RpcDelivery.Reliable)]
        public void SubmitMovementInputRpc(
            Vector2 input,
            bool jumpPressed,
            bool sprintPressed,
            uint sequence,
            uint epoch, RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            diagnosticSender = rpcParams.Receive.SenderClientId; diagnosticSequence = sequence; diagnosticEpoch = epoch;
            if (!ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId)) { DiagnosticMovement(DiagnosticAuthorizationFailure(rpcParams.Receive.SenderClientId)); return; }
            if (connectionInputSuspended) { DiagnosticMovement("ConnectionInputSuspended"); return; }
            if (waitingForRespawnAck)
            {
                LogRejectedInput("waiting for respawn acknowledgement");
                return;
            }
            if (forcedMovementLocked)
            {
                LogRejectedInput("forced movement is active");
                return;
            }
            if (epoch != movementEpoch)
            {
                LogRejectedInput("movement epoch mismatch");
                return;
            }
            if (playerState == null || !playerState.IsAlive.Value)
            {
                LogRejectedInput("player is not alive");
                return;
            }

            uint sequenceFloor = Math.Max(
                minimumAcceptedSequence,
                Math.Max(lastReceivedInputSequence, lastProcessedInputSequence));

            if (sequence <= sequenceFloor)
            {
                LogRejectedInput("duplicate or stale sequence");
                return;
            }
            uint sequenceWindowBase = Math.Max(
                minimumAcceptedSequence,
                lastProcessedInputSequence);

            if (sequence - sequenceWindowBase > MaxFutureSequenceLead)
            {
                // Rebase after a long packet-loss gap without simulating the
                // rejected command. This prevents a valid client from being
                // permanently locked outside the future-sequence window.
                serverInputQueue.Clear();
                minimumAcceptedSequence = sequence;
                lastReceivedInputSequence = sequence;
                LogRejectedInput("sequence is too far ahead");
                return;
            }
            if (!float.IsFinite(input.x) || !float.IsFinite(input.y))
            {
                LogRejectedInput("input is not finite");
                return;
            }
            if (serverInputQueue.Count >= MaxPendingServerInputs)
            {
                // Drop the newest command. Keeping the existing FIFO preserves
                // deterministic ordering and bounds memory under RPC floods.
                LogRejectedInput("pending input queue is full");
                return;
            }

            Vector2 validatedInput = Vector2.ClampMagnitude(input, 1f);

            MovementInputCommand command = new MovementInputCommand(sequence, validatedInput, MovementConstants.TickDeltaTime,jumpPressed, sprintPressed);

            serverInputQueue.Enqueue(command);

            lastReceivedInputSequence = sequence;
            DiagnosticMovement("AcceptedAndQueued", true);
        }

        private void LogRejectedInput(string reason)
        {
            if (!IsServer) return;
            DiagnosticMovement(reason);

            suppressedRejectionCount++;
            if (Time.unscaledTime < nextRejectionLogTime) return;

            Debug.LogWarning(
                $"[MOVEMENT] Rejected input | Client={OwnerClientId} | " +
                $"Reason={reason} | Suppressed={suppressedRejectionCount - 1} | " +
                $"Pending={serverInputQueue.Count}");

            suppressedRejectionCount = 0;
            nextRejectionLogTime = Time.unscaledTime + RejectionLogInterval;
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void ServerMovementStateResultRpc(
            ServerMovementState serverMovementState,
            RpcParams rpcParams = default)
        {
            ServerMovementStateReceived?.Invoke(serverMovementState);
        }

        [Rpc(SendTo.NotOwner, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
        public void RemoteMovementStateRpc(RemoteMovementSnapshot snapshot)
        {
            if (IsOwner) return;
            if (snapshot.ServerTime >= LastRemoteSnapshotTime)
            { LastRemoteSnapshotTime = snapshot.ServerTime; LastRemoteSnapshot = snapshot; }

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

        public void ServerResetInputSequence()
        {
            if (!IsServer) return;
            serverInputQueue.Clear();
            lastReceivedInputSequence = 0;
            lastProcessedInputSequence = 0;
            minimumAcceptedSequence = 0;
            nextRejectionLogTime = 0f;
            suppressedRejectionCount = 0;
            waitingForRespawnAck = false;
            forcedMovementLocked = false;
            forcedMovementEndSent = false;
            Debug.Log($"[MOVEMENT] ServerResetInputSequence for ClientId={OwnerClientId}");
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                serverInputQueue.Clear();
                lastReceivedInputSequence = 0;
                nextRejectionLogTime = 0f;
                suppressedRejectionCount = 0;
            }
            waitingForRespawnAck = false;
            minimumAcceptedSequence = 0;
            lastProcessedInputSequence = 0;
            forcedMovementLocked = false;
            forcedMovementEndSent = false;
            movementEpoch = 0;
            LastRemoteSnapshotTime = 0;
            LastRemoteSnapshot = default;
            base.OnNetworkDespawn();
        }

        public void ServerPrepareRespawn()
        {
            if (!IsServer) return;

            waitingForRespawnAck = true;
            respawnEpoch++;
            serverInputQueue.Clear();
            forcedMovementLocked = false;
            forcedMovementEndSent = false;
        }

        public void ServerRequestRespawnTeleport(
            Vector3 position,
            Quaternion rotation)
        {
            if (!IsServer) return;

            if (!HasConnectedOwner) return;
            RespawnTeleportRpc(position, rotation, respawnEpoch, RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Server)]
        private void RespawnTeleportRpc(
            Vector3 position,
            Quaternion rotation,
            uint epoch,
            RpcParams rpcParams = default)
        {
            if (!IsOwner) return;

            forcedMovementLocked = false;
            forcedMovementEndSent = false;
            ForcedMovementReleased?.Invoke();
            clientRespawnEpoch = epoch;
            RespawnTeleportReceived?.Invoke(position, rotation);
        }

        public void ClientConfirmRespawn(uint lastInputSequence)
        {
            if (!IsOwner || !IsSpawned) return;

            ConfirmRespawnRpc(lastInputSequence, clientRespawnEpoch);
        }

        [Rpc(SendTo.Server, RequireOwnership = true,
             Delivery = RpcDelivery.Reliable)]
        private void ConfirmRespawnRpc(uint lastInputSequence, uint epoch)
        {
            if (!IsServer || !waitingForRespawnAck || epoch != respawnEpoch)
                return;

            minimumAcceptedSequence = Math.Max(lastReceivedInputSequence, lastInputSequence);

            lastReceivedInputSequence = minimumAcceptedSequence;
            lastProcessedInputSequence = minimumAcceptedSequence;

            serverInputQueue.Clear();
            waitingForRespawnAck = false;

            RespawnAcknowledged?.Invoke();
        }

        public void ServerMarkInputProcessed(uint sequence)
        {
            if (!IsServer) return;

            if (sequence > lastProcessedInputSequence) lastProcessedInputSequence = sequence;
        }


        public void ServerBeginForcedMovement()
        {
            if (!IsServer || !IsSpawned) return;

            if (forcedMovementLocked) return;

            forcedMovementLocked = true;
            forcedMovementEndSent = false;
            movementEpoch++;
            minimumAcceptedSequence = Math.Max(lastReceivedInputSequence, lastProcessedInputSequence);
            serverInputQueue.Clear();

            if (HasConnectedOwner)
                ForcedMovementBeginRpc(movementEpoch, RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));
        }


        [Rpc(
            SendTo.SpecifiedInParams,
            Delivery = RpcDelivery.Reliable,
            InvokePermission = RpcInvokePermission.Server
        )]
        private void ForcedMovementBeginRpc(
            uint epoch,
            RpcParams rpcParams = default)
        {
            if (!IsOwner)return;
            if (epoch < movementEpoch) return;
            movementEpoch = epoch;
            forcedMovementLocked = true;
            ForcedMovementStarted?.Invoke(epoch);
        }


        public void ServerEndForcedMovement(
            Vector3 position,
            Quaternion rotation,
            float verticalVelocity)
        {
            if (!IsServer || !IsSpawned) return;
            if (!forcedMovementLocked)return;
            serverInputQueue.Clear();
            forcedMovementEndSent = true;
            if (!HasConnectedOwner)
            { forcedMovementLocked = false; forcedMovementEndSent = false; return; }
            ForcedMovementEndRpc(movementEpoch, position, rotation, verticalVelocity, RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));
        }

        [Rpc(
            SendTo.SpecifiedInParams,
            Delivery = RpcDelivery.Reliable,
            InvokePermission = RpcInvokePermission.Server
        )]
        private void ForcedMovementEndRpc(
            uint epoch,
            Vector3 position,
            Quaternion rotation,
            float verticalVelocity,
            RpcParams rpcParams = default)
        {
            if (!IsOwner) return;
            if (epoch != movementEpoch) return;
            ForcedMovementEnded?.Invoke(epoch, position, rotation, verticalVelocity);
        }

        public void ClientConfirmForcedMovement(uint epoch)
        {
            if (!IsOwner || !IsSpawned) return;
            ConfirmForcedMovementRpc(epoch);
        }

        [Rpc(
            SendTo.Server,
            RequireOwnership = true,
            Delivery = RpcDelivery.Reliable
        )]
        private void ConfirmForcedMovementRpc(uint epoch)
        {
            if (!IsServer || !forcedMovementLocked) return;
            if (epoch != movementEpoch) return;
            if (!forcedMovementEndSent)
            {
                LogRejectedInput("forced movement acknowledgement arrived before server end");
                return;
            }
            minimumAcceptedSequence = Math.Max(minimumAcceptedSequence, lastReceivedInputSequence);
            serverInputQueue.Clear();
            forcedMovementLocked = false;
            forcedMovementEndSent = false;
            ForcedMovementReleasedRpc(epoch, RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));
        }

        [Rpc(
            SendTo.SpecifiedInParams,
            Delivery = RpcDelivery.Reliable,
            InvokePermission = RpcInvokePermission.Server
        )]
        private void ForcedMovementReleasedRpc(
            uint epoch,
            RpcParams rpcParams = default)
        {
            if (!IsOwner) return;
            if (epoch != movementEpoch) return;
            forcedMovementLocked = false;
            ForcedMovementReleased?.Invoke();
        }

    }
}
