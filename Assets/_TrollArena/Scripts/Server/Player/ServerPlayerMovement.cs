using TrollArena.Server.Player;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

public class ServerPlayerMovement : NetworkBehaviour, IKnockbackReceiver
{
    private enum SlipPhase
    {
        None,
        Sliding,
        Falling,
        GetUp
    }
    private SlipPhase slipPhase = SlipPhase.None;
    private float phaseRemainingTime;
    private const float SlipDuration = 0.45f;
    private const float FallDuration = 0.8f;
    private const float GetUpDuration = 0.5f;
    [Header("Knockback")]
    [SerializeField] private float knockbackDistance = 15f;
    [SerializeField] private float knockbackDuration = 0.35f;

    [SerializeField] private PlayerMovementSimulation simulation;

    private NetworkPlayerMovement networkMovement;
    private Vector3 initialSpawnPosition;
    private Quaternion initialSpawnRotation;
    private uint lastProcessedInputSequence;
    private const float RemoteSnapshotRate = 20f;
    private const float RemoteSnapshotInterval = 1f / RemoteSnapshotRate;
    private const int MaxMovementStepsPerFixedUpdate = 4;
    private const int MaxStoredMovementTicks = 12;
    private const double MovementBudgetEpsilon = 0.000001d;
    private NetworkPlayerState playerState;
    private NetworkPlayerStamina playerStamina;

    private float remoteSnapshotAccumulator;
    private double movementSimulationBudget;
    private PlayerRespawnSystem respawnSystem;
    public float ReconnectVerticalVelocity => simulation != null ? simulation.VerticalVelocity : 0f;
    public void ReplayReconnectMovement()
    {
        if (IsServer && IsSpawned)
        {
            networkMovement.ServerReplayReconnectMovement(transform.position, transform.rotation, ReconnectVerticalVelocity);
            SendOwnerAuthoritativeState();
        }
    }
    private void Awake()
    {
        networkMovement = GetComponent<NetworkPlayerMovement>();
        playerState = GetComponent<NetworkPlayerState>();
        playerStamina = GetComponent<NetworkPlayerStamina>();
        lastProcessedInputSequence = 0;
        remoteSnapshotAccumulator = 0f;
        movementSimulationBudget = 0d;

    }
    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        if (IsServer && networkMovement != null)
        {
            respawnSystem = FindFirstObjectByType<PlayerRespawnSystem>();
            initialSpawnPosition = transform.position;
            initialSpawnRotation = transform.rotation;
            networkMovement.RespawnAcknowledged += HandleRespawnAck;
            Debug.Log(
    $"[SERVER MOVEMENT SPAWN] " +
    $"ClientId={OwnerClientId}, " +
    $"Position={transform.position}"
);
        }
    }

    public void ServerResetInputSequence()
    {
        lastProcessedInputSequence = 0;
        movementSimulationBudget = 0d;
        remoteSnapshotAccumulator = 0f;
    }

    public override void OnNetworkDespawn()
    {
        if (networkMovement != null)
        {
            networkMovement.RespawnAcknowledged -= HandleRespawnAck;
        }
        movementSimulationBudget = 0d;

        base.OnNetworkDespawn();
    }

    private void HandleRespawnAck()
    {
        lastProcessedInputSequence = networkMovement.LastAcceptedInputSequence;
        movementSimulationBudget = 0d;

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
        if (Time.frameCount % 100 == 0)
        {
            Debug.Log(
                $"[MOVEMENT DEBUG] " +
                $"Player={OwnerClientId} | " +
                $"Phase={playerState?.MovementPhase.Value} | " +
                $"Forced={playerState?.IsInForcedMovement} | " +
                $"Locked={networkMovement.IsForcedMovementLocked}"
            );
        }
        if (playerState != null && playerState.IsInForcedMovement)
        {
            movementSimulationBudget = 0d;
            UpdateForcedMovement();
            SendOwnerAuthoritativeState();
        }
        else if (networkMovement.IsForcedMovementLocked ||
                 networkMovement.IsWaitingForRespawnAck)
        {
            movementSimulationBudget = 0d;
        }
        else
        {
            movementSimulationBudget = System.Math.Min(
                movementSimulationBudget + Time.fixedDeltaTime,
                MovementConstants.TickDeltaTime * MaxStoredMovementTicks);
            ProcessPendingInputs();
        }

        remoteSnapshotAccumulator += Time.fixedDeltaTime;

        while (remoteSnapshotAccumulator >= RemoteSnapshotInterval)
        {
            remoteSnapshotAccumulator -= RemoteSnapshotInterval;
            SendRemoteSnapshot();
        }
    }
    private void UpdateForcedMovement()
    {
        float deltaTime = Time.fixedDeltaTime;

        switch (playerState.MovementPhase.Value)
        {
            case ForcedMovementPhase.Slipping:
                simulation.SimulateSlip(deltaTime);
                phaseRemainingTime -= deltaTime;

                if (phaseRemainingTime <= 0f)
                {
                    simulation.StopSlip();

                    playerState.ServerSetMovementPhase(
                        ForcedMovementPhase.Falling
                    );

                    phaseRemainingTime = FallDuration;
                }
                break;

            case ForcedMovementPhase.Falling:
                simulation.Simulate(Vector2.zero, deltaTime, 0f, false);

                phaseRemainingTime -= deltaTime;

                if (phaseRemainingTime <= 0f)
                {
                    playerState.ServerSetMovementPhase(ForcedMovementPhase.GettingUp);

                    phaseRemainingTime = GetUpDuration;
                }
                break;

            case ForcedMovementPhase.GettingUp: 
                simulation.Simulate(Vector2.zero, deltaTime, 0f, false);

                phaseRemainingTime -= deltaTime;

                if (phaseRemainingTime <= 0f)
                {
                    playerState.ServerSetMovementPhase(ForcedMovementPhase.Normal);
                    playerState.ServerClearForcedMovementTimer();
                    networkMovement.ServerEndForcedMovement(transform.position, transform.rotation, simulation.VerticalVelocity);
                }
                break;

            case ForcedMovementPhase.Knockback:
                {
                    simulation.SimulateKnockback(deltaTime);

                    phaseRemainingTime -= deltaTime;

                    if (phaseRemainingTime <= 0f)
                    {
                        simulation.StopKnockback();

                        playerState.ServerSetMovementPhase(
                            ForcedMovementPhase.Normal
                        );
                        playerState.ServerClearForcedMovementTimer();
                        networkMovement.ServerEndForcedMovement(
                            transform.position,
                            transform.rotation,
                            simulation.VerticalVelocity
                        );

                        Debug.Log(
                            $"[GLOVE] Knockback finished | " +
                            $"Victim={OwnerClientId} | " +
                            $"Position={transform.position}"
                        );
                    }

                    break;
                }
        }
    }
    private void ProcessPendingInputs()
    {
        if (networkMovement.IsWaitingForRespawnAck) return;
        bool processedAnyInput = false;

        int examinedInputs = 0;
        int simulatedSteps = 0;

        while (examinedInputs < MaxMovementStepsPerFixedUpdate &&
               simulatedSteps < MaxMovementStepsPerFixedUpdate &&
               movementSimulationBudget + MovementBudgetEpsilon >= MovementConstants.TickDeltaTime &&
               networkMovement.TryDequeueServerInput(out MovementInputCommand command))
        {
            examinedInputs++;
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
                isStunned = playerState.IsActionDisabled;

                stateSpeedMultiplier = isStunned ? 0f : playerState.MovementSpeedMultiplier.Value;
            }
            if(playerStamina != null)
            {
                hasStamina = playerStamina.HasStamina;
            }

            bool jumpPressed = command.JumpPressed && !isStunned;
            MovementSpeedRule.ApplyMovementSpeedRule(validatedInput, command.SprintRequested, isStunned, stateSpeedMultiplier, hasStamina, out float finalSpeedMultiplier, out bool isSprinting);
            
            simulation.Simulate(validatedInput, MovementConstants.TickDeltaTime, finalSpeedMultiplier, jumpPressed);
            movementSimulationBudget = System.Math.Max(
                0d,
                movementSimulationBudget - MovementConstants.TickDeltaTime);
            simulatedSteps++;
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
        if (NetworkManager == null || !NetworkManager.ConnectedClients.ContainsKey(OwnerClientId)) return;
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
            NetworkManager.ServerTime.Time,
            simulation.IsGrounded
        );

        networkMovement.RemoteMovementStateRpc(
            snapshot
        );
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsServer || !IsSpawned || !other.isTrigger ||
            !other.TryGetComponent<FallRespawnZone>(out var zone) || !zone.isActiveAndEnabled)
            return;

        ServerRecoverFromFall(zone.RespawnPoint);
    }

    private void ServerRecoverFromFall(Transform safePoint)
    {
        if (simulation == null || networkMovement == null ||
            playerState == null || !playerState.IsAlive.Value || networkMovement.IsWaitingForRespawnAck)
            return;

        simulation.StopSlip();
        simulation.StopKnockback();
        phaseRemainingTime = 0f;
        playerState.ServerSetMovementPhase(ForcedMovementPhase.Normal);
        playerState.ServerClearForcedMovementTimer();
        if (respawnSystem == null)
        {
            respawnSystem = FindFirstObjectByType<PlayerRespawnSystem>();
        }

        if (respawnSystem != null && respawnSystem.TryGetSafeRespawnPose(OwnerClientId, out Vector3 position, out Quaternion rotation))
        {
            ServerTeleportForRespawn(position, rotation);
            return;
        }
        ServerTeleportForRespawn(
            safePoint != null ? safePoint.position : initialSpawnPosition,
            safePoint != null ? safePoint.rotation : initialSpawnRotation);
    }

    public void ServerTeleportForRespawn(Vector3 position, Quaternion rotation)
    {
        if (!IsServer || !IsSpawned) return;
        simulation.StopSlip();
        simulation.StopKnockback();

        slipPhase = SlipPhase.None;
        phaseRemainingTime = 0f;

        playerState.ServerSetMovementPhase(ForcedMovementPhase.Normal);

        playerState.ServerClearForcedMovementTimer();
        networkMovement.ServerPrepareRespawn();
        movementSimulationBudget = 0d;

        simulation.ApplyState(position, rotation, 0f);

        networkMovement.ServerRequestRespawnTeleport(position, rotation);

        remoteSnapshotAccumulator = 0f;

        Debug.Log(
            $"[RESPAWN] Server teleported player {OwnerClientId}"
        );
    }
    public void ServerApplyBananaSlip(
    Vector3 direction,
    float distance,
    float duration)
    {
        if (!IsServer || !IsSpawned || simulation == null) return;

        if (playerState == null || !playerState.IsAlive.Value) return;

        if (playerState.IsInForcedMovement) return;

        if (networkMovement.IsForcedMovementLocked) return;

        networkMovement.ServerBeginForcedMovement();

        playerState.ServerSetMovementPhase(ForcedMovementPhase.Slipping);
        playerState.ServerSetForcedMovementTimer(SlipDuration + FallDuration + GetUpDuration);

        phaseRemainingTime = SlipDuration;

        simulation.BeginSlip(direction, distance, SlipDuration);
    }

    public bool ServerApplyKnockback(Vector3 direction)
    {
        if (!IsServer || !IsSpawned || simulation == null)
            return false;

        if (playerState == null || !playerState.IsAlive.Value)
            return false;

        if (networkMovement == null)
            return false;

        if (playerState.IsInForcedMovement)
            return false;

        if (networkMovement.IsForcedMovementLocked)
            return false;

        networkMovement.ServerBeginForcedMovement();

        playerState.ServerSetMovementPhase(
            ForcedMovementPhase.Knockback
        );
        playerState.ServerSetForcedMovementTimer(
    knockbackDuration
);
        phaseRemainingTime = knockbackDuration;

        simulation.BeginKnockback(
            direction,
            knockbackDistance,
            knockbackDuration
        );


        return true;
    }

}
