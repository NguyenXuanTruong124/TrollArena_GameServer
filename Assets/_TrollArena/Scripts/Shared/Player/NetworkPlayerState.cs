using System.Collections;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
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
        private Coroutine slowCoroutine;
        private Coroutine stunCoroutine;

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
            if (!IsServer)
                return;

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
            MovementSpeedMultiplier.Value = 1f;
            IsSlowed.Value = false;
            IsStunned.Value = false;

            Debug.Log(
                $"[PLAYER STATE] Temporary effects cleared | ClientId={OwnerClientId}"
            );
        }
    }
}
