using System;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Result
{
    public class MatchResultNetworkBridge : NetworkBehaviour
    {
        public static event Action<MatchResultSnapshot> MatchResultReceived;

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncMatchResultRpc(
            MatchResultSnapshot matchResultSnapshot,
            RpcParams rpcParams = default)
        {
            Debug.Log("Match result received");
            MatchResultReceived?.Invoke(matchResultSnapshot);
        }
    }
}
