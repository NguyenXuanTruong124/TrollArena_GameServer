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
    private NetworkPlayerStamina playerStamina;

    private float remoteSnapshotAccumulator;
    private void Awake()
    {
        networkMovement = GetComponent<NetworkPlayerMovement>();
        playerState = GetComponent<NetworkPlayerState>();
        playerStamina = GetComponent<NetworkPlayerStamina>();
        lastProcessedInputSequence = 0;
        remoteSnapshotAccumulator = 0f;

    }
    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        if (IsServer && networkMovement != null)
        {
            networkMovement.RespawnAcknowledged += HandleRespawnAck;
        }
    }

    public override void OnNetworkDespawn()
    {
        if (networkMovement != null)
        {
            networkMovement.RespawnAcknowledged -= HandleRespawnAck;
        }

        base.OnNetworkDespawn();
    }

    private void HandleRespawnAck()
    {
        lastProcessedInputSequence = networkMovement.LastAcceptedInputSequence;

        Debug.Log(
            $"[RESPAWN] ACK received | ClientId={OwnerClientId} | " +
            $"Sequence={lastProcessedInputSequence}"
        );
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

        remoteSnapshotAccumulator += Time.fixedDeltaTime;

        while (remoteSnapshotAccumulator >= RemoteSnapshotInterval)
        {
            remoteSnapshotAccumulator -= RemoteSnapshotInterval;
            SendRemoteSnapshot();
        }
    }
    private void ProcessPendingInputs()
    {
        if (networkMovement.IsWaitingForRespawnAck) return;
        bool processedAnyInput = false;

        while (networkMovement.TryDequeueServerInput(out MovementInputCommand command))
        {
            if (playerState != null && !playerState.IsAlive.Value) continue;
            if (!MovementInputValidator.TryValidate(command.Input, out Vector2 validatedInput))
            {
                continue;
            }

            float stateSpeedMultiplier = 1f;
            bool isStunned = false;
            bool hasStamina = false;
            if (playerState != null)
            {
                isStunned = playerState.IsStunned.Value;

                stateSpeedMultiplier = isStunned ? 0f : playerState.MovementSpeedMultiplier.Value;
            }
            if(playerStamina != null)
            {
                hasStamina = playerStamina.HasStamina;
            }

            bool jumpPressed = command.JumpPressed && !isStunned;
            MovementSpeedRule.ApplyMovementSpeedRule(validatedInput, command.SprintRequested, isStunned, stateSpeedMultiplier, hasStamina, out float finalSpeedMultiplier, out bool isSprinting);
            
            simulation.Simulate(validatedInput, MovementConstants.TickDeltaTime, finalSpeedMultiplier, jumpPressed);
            if (playerStamina != null)
            {
                if (isSprinting)
                {
                    playerStamina.ServerConsume(MovementConstants.TickDeltaTime);
                }
                else
                {
                    playerStamina.ServerRecover(MovementConstants.TickDeltaTime);
                }
            }

            lastProcessedInputSequence = command.Sequence;
            networkMovement.ServerMarkInputProcessed(command.Sequence);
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

    public void ServerTeleportForRespawn(Vector3 position, Quaternion rotation)
    {
        if (!IsServer || !IsSpawned) return;

        networkMovement.ServerPrepareRespawn();

        simulation.ApplyState(position, rotation, 0f);

        networkMovement.ServerRequestRespawnTeleport(position, rotation);

        remoteSnapshotAccumulator = 0f;

        Debug.Log(
            $"[RESPAWN] Server teleported player {OwnerClientId}"
        );
    }
}
