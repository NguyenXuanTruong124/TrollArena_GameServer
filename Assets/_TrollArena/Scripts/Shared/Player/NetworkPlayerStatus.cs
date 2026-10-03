using System.Collections;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class NetworkPlayerStatus : NetworkBehaviour
    {
        public NetworkVariable<float> MovementSpeedMultiplier =
            new(
                1f,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );

        public NetworkVariable<bool> IsFrozen =
            new(
                false,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );

        private Coroutine slowCoroutine;

        public void ServerApplyIceEffect(
            float speedMultiplier,
            float duration)
        {
            if (!IsServer)
                return;

            speedMultiplier =
                Mathf.Clamp01(speedMultiplier);

            if (slowCoroutine != null)
                StopCoroutine(slowCoroutine);

            slowCoroutine = StartCoroutine(
                IceEffectRoutine(
                    speedMultiplier,
                    duration
                )
            );
        }

        private IEnumerator IceEffectRoutine(
            float speedMultiplier,
            float duration)
        {
            MovementSpeedMultiplier.Value =
                speedMultiplier;

            IsFrozen.Value = true;

            Debug.Log(
                $"[ICE STATUS] Player={OwnerClientId}, " +
                $"Speed={speedMultiplier}, " +
                $"Duration={duration}"
            );

            yield return new WaitForSeconds(duration);

            MovementSpeedMultiplier.Value = 1f;
            IsFrozen.Value = false;

            slowCoroutine = null;

            Debug.Log(
                $"[ICE STATUS] Player={OwnerClientId} recovered."
            );
        }
    }
}