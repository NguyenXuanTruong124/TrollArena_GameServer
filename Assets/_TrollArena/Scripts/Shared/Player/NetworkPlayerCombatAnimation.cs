using System;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class NetworkPlayerCombatAnimation : NetworkBehaviour
    {
        public event Action PunchReceived;
        public event Action HitReceived;

        public void ServerPlayPunch()
        {
            if (!IsServer || !IsSpawned) return;
            Debug.Log($"[ANIM SERVER] Punch | Player={OwnerClientId}");
            PlayPunchRpc();
        }

        public void ServerPlayHit()
        {
            if (!IsServer || !IsSpawned) return;
            Debug.Log($"[ANIM SERVER] Hit | Player={OwnerClientId}");
            PlayHitRpc();
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayPunchRpc()
        {
            Debug.Log(
        $"[ANIM CLIENT] Punch | Player={OwnerClientId} | " +
        $"Listeners={PunchReceived?.GetInvocationList().Length ?? 0}"
    );
            PunchReceived?.Invoke();
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayHitRpc()
        {
            Debug.Log(
        $"[ANIM CLIENT] Hit | Player={OwnerClientId} | " +
        $"Listeners={HitReceived?.GetInvocationList().Length ?? 0}"
    );
            HitReceived?.Invoke();
        }
    }
}