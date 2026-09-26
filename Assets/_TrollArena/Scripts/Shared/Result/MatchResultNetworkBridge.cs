using System;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Result
{
    public class MatchResultNetworkBridge : NetworkBehaviour
    {
        public static event Action<MatchResultSnapshot> MatchResultReceived;

        [Rpc(SendTo.SpecifiedInParams)]
        public void SyncMatchResultRpc(
            MatchResultSnapshot matchResultSnapshot,
            RpcParams rpcParams = default)
        {
            Debug.Log("Match result received");
            MatchResultReceived?.Invoke(matchResultSnapshot);
        }
    }
}
