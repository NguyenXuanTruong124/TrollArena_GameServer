using System;
using Unity.Netcode;

namespace TrollArena.Shared.Combat
{
    public class BombCameraShakeReceiver : NetworkBehaviour
    {
        public static event Action<float, float> CameraShakeRequested;

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void TriggerCameraShakeRpc(
            float intensity,
            float duration,
            RpcParams rpcParams = default)
        {
            if (!IsClient || !IsOwner)
                return;

            CameraShakeRequested?.Invoke(
                intensity,
                duration
            );
        }
    }
}