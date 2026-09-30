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

    private float remoteSnapshotAccumulator;
    private void Awake()
    {
        networkMovement = GetComponent<NetworkPlayerMovement>();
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

        // 1. Xử lý input của player.
        ProcessPendingInputs();

        // 2. Remote snapshot có tick riêng 20 Hz.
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

            simulation.Simulate(
                validatedInput,
                MovementConstants.TickDeltaTime
            );

            // Chỉ ACK sau khi server thực sự simulate command.
            lastProcessedInputSequence =
                command.Sequence;

            processedAnyInput = true;
        }

        // Owner reconciliation chỉ cần state mới
        // khi server vừa process input.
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
