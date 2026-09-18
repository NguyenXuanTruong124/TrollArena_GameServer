using NUnit.Framework;
using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Room
{
    public class NetworkRoomClient : NetworkBehaviour
    {
        public static event Action<ulong, NetworkRoomClient> CreateRoomRequested;
        public string CurrentRoomId { get; private set; }

        public event Action<string> RoomCreated;

        public static event Action<ulong, string, NetworkRoomClient> JoinRoomRequested;

        public static event Action<ulong, NetworkRoomClient> LeaveRoomRequested;

        public static event Action<ulong, bool, NetworkRoomClient> SetPlayerReadyRequested;

        public static event Action RoomLeft;

        public static event Action<NetworkRoomClient> NetworkRoomSpawned;

        public static event Action<NetworkRoomClient> NetworkRoomDespawned;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (!IsClient || !IsOwner) return;
            NetworkRoomSpawned?.Invoke(this);
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            if (!IsClient || !IsOwner) return;
            NetworkRoomDespawned?.Invoke(this);
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void CreateRoomRpc()
        {
            Debug.Log(
                $"[ROOM] Create room request received. " +
                $"ClientId={OwnerClientId}"
            );
            CreateRoomRequested?.Invoke(OwnerClientId, this);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void CreateRoomResultRpc(
            string roomId,
            RpcParams rpcParams = default)
        {
            CurrentRoomId = roomId;

            Debug.Log(
                $"[ROOM] Room created successfully. " +
                $"RoomId={roomId}"
            );

            RoomCreated?.Invoke(roomId);
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void JoinRoomRpc(string roomId)
        {
            Debug.Log(
                $"[ROOM] Join room request received. " +
                $"ClientId={OwnerClientId}, " +
                $"RoomId={roomId}"
            );

            JoinRoomRequested?.Invoke(OwnerClientId, roomId, this);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void JoinRoomResultRpc(
            string roomId,
            RpcParams rpcParams = default)
        {
            CurrentRoomId = roomId;
            Debug.Log(
                $"[ROOM] Joined room successfully. " +
                $"RoomId={roomId}"
            );
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void LeaveRoomRpc()
        {
            Debug.Log(
                $"[ROOM] Leave room request received. " +
                $"ClientId={OwnerClientId} "
            );
            LeaveRoomRequested?.Invoke(OwnerClientId, this);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void LeaveRoomResultRpc(
            RpcParams rpcParams = default)
        {
            Debug.Log(
                $"[ROOM] Left room successfully. " +
                $"RoomId={CurrentRoomId}"
            );

            CurrentRoomId = null;
            RoomLeft?.Invoke();
        }

        [Rpc(SendTo.Server, RequireOwnership =true)]
        public void SetPlayerReadyRpc(
            bool isReady)
        {
            Debug.Log(
                $"[STATE] Set ready request received. " +
                $"ClientId={OwnerClientId} "
            );
            SetPlayerReadyRequested?.Invoke(OwnerClientId, isReady, this);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void SetPlayerReadyResultRpc(
            bool isReady,
            RpcParams rpcParams = default)
        {
            Debug.Log(
                $"[STATE] Set ready successfully. " +
                $"ClientId={OwnerClientId} " +
                $"IsReady={isReady}"
            );
        }
    }
}
