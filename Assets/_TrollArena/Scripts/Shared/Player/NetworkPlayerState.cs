using System.Collections;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public enum ForcedMovementPhase : byte
    {
        Normal = 0,
        Slipping = 1,
        Falling = 2,
        GettingUp = 3,
        Knockback = 4
    }
    public class NetworkPlayerState : NetworkBehaviour
    {
        public NetworkVariable<FixedString64Bytes> PlayerId = new NetworkVariable<FixedString64Bytes>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        public NetworkVariable<bool> IsAlive = new NetworkVariable<bool>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public NetworkVariable<float> MovementSpeedMultiplier =
    new(
        1f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

        public NetworkVariable<bool> IsSlowed =
            new(
                false,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );
        public NetworkVariable<bool> IsStunned =
    new(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

        public NetworkVariable<ForcedMovementPhase> MovementPhase = new(
            ForcedMovementPhase.Normal,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public NetworkVariable<bool> IsThunderShocked = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public NetworkVariable<bool> IsUsingMagnet = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        private Coroutine thunderShockCoroutine;

        public bool IsInForcedMovement => MovementPhase.Value != ForcedMovementPhase.Normal;
        private Coroutine slowCoroutine;
        private Coroutine stunCoroutine;
        public void ServerSetMovementPhase(ForcedMovementPhase phase)
        {
            if (!IsServer) return;
            MovementPhase.Value = phase;
        }
        public void ServerApplySlow(
            float speedMultiplier,
            float duration)
        {
            if (!IsServer)
                return;

            if (slowCoroutine != null)
                StopCoroutine(slowCoroutine);

            slowCoroutine = StartCoroutine(
                SlowRoutine(speedMultiplier, duration)
            );
        }

        private IEnumerator SlowRoutine(
            float speedMultiplier,
            float duration)
        {
            MovementSpeedMultiplier.Value =
                Mathf.Clamp01(speedMultiplier);

            IsSlowed.Value = true;

            yield return new WaitForSeconds(duration);

            MovementSpeedMultiplier.Value = 1f;
            IsSlowed.Value = false;

            slowCoroutine = null;
        }

        public void ServerApplyStun(float duration)
        {
            if (!IsServer) return;
            if (thunderShockCoroutine != null)
            {
                StopCoroutine(thunderShockCoroutine);
                thunderShockCoroutine = null;
                IsThunderShocked.Value = false;
            }
            if (stunCoroutine != null)
                StopCoroutine(stunCoroutine);

            stunCoroutine = StartCoroutine(
                StunRoutine(duration)
            );
        }

        private IEnumerator StunRoutine(float duration)
        {
            IsStunned.Value = true;

            Debug.Log(
                $"[PLAYER STATE] Player={OwnerClientId} stunned. " +
                $"Duration={duration}"
            );

            yield return new WaitForSeconds(duration);

            IsStunned.Value = false;
            stunCoroutine = null;

            Debug.Log(
                $"[PLAYER STATE] Player={OwnerClientId} stun ended."
            );
        }

        public void ServerClearTemporaryEffects()
        {
            if (!IsServer)
                return;
            if (slowCoroutine != null)
            {
                StopCoroutine(slowCoroutine);
                slowCoroutine = null;
            }
            if (stunCoroutine != null)
            {
                StopCoroutine(stunCoroutine);
                stunCoroutine = null;
            }
            if (thunderShockCoroutine != null)
            {
                StopCoroutine(thunderShockCoroutine);
                thunderShockCoroutine = null;
            }

            IsThunderShocked.Value = false;
            MovementSpeedMultiplier.Value = 1f;
            IsSlowed.Value = false;
            IsStunned.Value = false;

            Debug.Log(
                $"[PLAYER STATE] Temporary effects cleared | ClientId={OwnerClientId}"
            );
        }
        public void ServerApplyThunderShock(float duration)
        {
            if (!IsServer || !IsSpawned || !IsAlive.Value)
                return;

            if (thunderShockCoroutine != null)
            {
                StopCoroutine(thunderShockCoroutine);
                thunderShockCoroutine = null;
            }

            if (stunCoroutine != null)
            {
                StopCoroutine(stunCoroutine);
                stunCoroutine = null;
            }

            thunderShockCoroutine = StartCoroutine(
                ThunderShockRoutine(duration)
            );
        }

        private IEnumerator ThunderShockRoutine(float duration)
        {
            IsThunderShocked.Value = true;
            IsStunned.Value = true;

            Debug.Log(
                $"[THUNDER] Shock started | Player={OwnerClientId} | " +
                $"Duration={duration}"
            );

            yield return new WaitForSeconds(duration);

            IsThunderShocked.Value = false;
            IsStunned.Value = false;
            thunderShockCoroutine = null;

            Debug.Log(
                $"[THUNDER] Shock ended | Player={OwnerClientId}"
            );
        }
    }
}
