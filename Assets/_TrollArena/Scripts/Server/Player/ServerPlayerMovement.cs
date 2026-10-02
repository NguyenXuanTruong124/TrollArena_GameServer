using TrollArena.Server.Player;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

public class ServerPlayerMovement : NetworkBehaviour
{
    [SerializeField] private PlayerMovementSimulation simulation;

    private NetworkPlayerMovement networkMovement;
    private uint lastProcessedInputSequence;
    private const float RemoteSnapshotRate = 20f;
    private const float RemoteSnapshotInterval = 1f / RemoteSnapshotRate;
    private NetworkPlayerState playerState;

    private float remoteSnapshotAccumulator;
    private void Awake()
    {
        networkMovement = GetComponent<NetworkPlayerMovement>();
        playerState = GetComponent<NetworkPlayerState>();
        lastProcessedInputSequence = 0;
        remoteSnapshotAccumulator = 0f;

    }

    private void FixedUpdate()
    {
        if (!IsServer || !IsSpawned)
            return;

        if (networkMovement == null)
            return;

        if (simulation == null)
            return;

        ProcessPendingInputs();

        remoteSnapshotAccumulator +=
            Time.fixedDeltaTime;

        while (remoteSnapshotAccumulator >=
               RemoteSnapshotInterval)
        {
            remoteSnapshotAccumulator -=
                RemoteSnapshotInterval;

            SendRemoteSnapshot();
        }
    }
    private void ProcessPendingInputs()
    {
        bool processedAnyInput = false;

        while (networkMovement.TryDequeueServerInput(
                   out MovementInputCommand command))
        {
            if (!MovementInputValidator.TryValidate(
                    command.Input,
                    out Vector2 validatedInput))
            {
                continue;
            }
            float speedMultiplier = 1f;

            if (playerState != null)
            {
                speedMultiplier =
                    playerState.IsStunned.Value
                        ? 0f
                        : playerState.MovementSpeedMultiplier.Value;
            }
            simulation.Simulate(
                validatedInput,
                MovementConstants.TickDeltaTime,
                speedMultiplier
            );

            lastProcessedInputSequence =
                command.Sequence;

            processedAnyInput = true;
        }

        if (processedAnyInput)
        {
            SendOwnerAuthoritativeState();
        }
    }

    private void SendOwnerAuthoritativeState()
    {
        ServerMovementState state = new(
            transform.position,
            transform.rotation,
            lastProcessedInputSequence,
            simulation.VerticalVelocity
        );

        networkMovement.ServerMovementStateResultRpc(
            state,
            networkMovement.RpcTarget.Single(
                OwnerClientId,
                RpcTargetUse.Temp
            )
        );
    }

    private void SendRemoteSnapshot()
    {
        RemoteMovementSnapshot snapshot = new(
            transform.position,
            transform.rotation,
            NetworkManager.ServerTime.Time
        );

        networkMovement.RemoteMovementStateRpc(
            snapshot
        );
    }
}
