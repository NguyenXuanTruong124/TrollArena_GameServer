using System;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Room
{
    public class RoomNetworkBridge : NetworkBehaviour
    {
        public static event Action<RoomStateSnapshot> OnRoomStateChanged;
        public static event Action<RoomNetworkBridge> BridgeSpawned;
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void RoomStateUpdatedRpc(
            RoomStateSnapshot stateSnapshot,
            RpcParams rpcParams = default)
        {
            Debug.Log(
                $"RoomID={stateSnapshot.RoomId} " +
                $"HostClientId={stateSnapshot.HostClientId} "
            );
            foreach (RoomPlayerSnapshot roomPlayerSnapshot in stateSnapshot.Players)
            {
                Debug.Log(
                $"RoomID={stateSnapshot.RoomId} " +
                $"GameMode={stateSnapshot.GameMode} " +
                $"HostClientId={stateSnapshot.HostClientId} " +
                $"ClientId={roomPlayerSnapshot.ClientId} " +
                $"PlayerId={roomPlayerSnapshot.PlayerId} " +
                $"IsReady={roomPlayerSnapshot.IsReady} " +
                $"MatchStartTime={stateSnapshot.MatchStartTime} " +
                $"MatchEndTime={stateSnapshot.MatchEndTime}"
            );
            }
            OnRoomStateChanged?.Invoke(stateSnapshot);
        }
        public override void OnNetworkSpawn()
        {
            if (!IsClient) return;
            base.OnNetworkSpawn();
            BridgeSpawned?.Invoke(this);
        }
    }
}
