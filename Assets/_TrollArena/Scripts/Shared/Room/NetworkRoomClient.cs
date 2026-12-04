using System;
using TrollArena.Server.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Room
{
    public class NetworkRoomClient : NetworkBehaviour
    {
        public static event Action<ulong, ReconnectRequest, NetworkRoomClient> ReconnectRequested;
        public event Action<ReconnectResult> ReconnectResponded;
        public static event Action<ulong, ReconnectRequest, NetworkRoomClient> SynchronizationAcknowledged;
        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void AcknowledgeReconnectRpc(string acknowledgementJson, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || acknowledgementJson == null || acknowledgementJson.Length > 2048) return;
            ReconnectRequest ack;
            try { ack = JsonUtility.FromJson<ReconnectRequest>(acknowledgementJson); }
            catch (Exception) { return; }
            if (ack != null) SynchronizationAcknowledged?.Invoke(rpcParams.Receive.SenderClientId, ack, this);
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void RequestReconnectRpc(string requestJson, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || requestJson == null || requestJson.Length > 1024) return;
            ReconnectRequest request;
            try { request = JsonUtility.FromJson<ReconnectRequest>(requestJson); }
            catch (Exception) { return; }
            if (request != null) ReconnectRequested?.Invoke(rpcParams.Receive.SenderClientId, request, this);
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void ReconnectResultRpc(string resultJson, RpcParams rpcParams = default)
        {
            ReconnectResponded?.Invoke(JsonUtility.FromJson<ReconnectResult>(resultJson));
        }
        public static event Action<ulong, NetworkRoomClient, GameMode> CreateRoomRequested;
        public string CurrentRoomId { get; private set; }

        public event Action<string> RoomCreated;
        public event Action<string> RoomJoined;
        public event Action<string> RoomCreateFailed;
        public event Action<string> RoomJoinFailed;
        public static event Action<ulong, string, NetworkRoomClient> JoinRoomRequested;

        public static event Action<ulong, NetworkRoomClient> LeaveRoomRequested;

        public static event Action<ulong, bool, NetworkRoomClient> SetPlayerReadyRequested;

        public static event Action RoomLeft;

        public static event Action<NetworkRoomClient> NetworkRoomSpawned;

        public static event Action<NetworkRoomClient> NetworkRoomDespawned;

        public static event Action<ulong, NetworkRoomClient> StartGameRequested;

        public static event Action<ulong, NetworkRoomClient, GameMode> ChangeGameModeRequested;
        public static event Action<ulong, NetworkRoomClient, MapId> ChangeMapRequested;
        public static event Action<ulong, NetworkRoomClient> ReturnToLobbyRequested;
        public static event Action<ulong, string> UpdateAvatarRequested;
        public static event Action ReturnToLobbyAccepted;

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
        public void UpdateAvatarRpc(string avatarId)
        {
            Debug.Log($"[ROOM] Update avatar request received. ClientId={OwnerClientId}, AvatarId={avatarId}");
            UpdateAvatarRequested?.Invoke(OwnerClientId, avatarId);
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void CreateRoomRpc(GameMode gameMode)
        {
            Debug.Log(
                $"[ROOM] Create room request received. " +
                $"ClientId={OwnerClientId}"
            );
            CreateRoomRequested?.Invoke(OwnerClientId, this, gameMode);
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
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
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void CreateRoomFailedRpc(
    string error,
    RpcParams rpcParams = default)
        {
            Debug.LogWarning($"[ROOM] Create failed: {error}");
            RoomCreateFailed?.Invoke(error);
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
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void JoinRoomFailedRpc(
    string error,
    RpcParams rpcParams = default)
        {
            Debug.LogWarning($"[ROOM] Join failed: {error}");
            RoomJoinFailed?.Invoke(error);
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void JoinRoomResultRpc(
            string roomId,
            RpcParams rpcParams = default)
        {
            CurrentRoomId = roomId;
            Debug.Log(
                $"[ROOM] Joined room successfully. " +
                $"RoomId={roomId}"
            );
            RoomJoined?.Invoke(roomId);
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void LeaveRoomRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
            Debug.Log(
                $"[ROOM] Leave room request received. " +
                $"ClientId={OwnerClientId} "
            );
            LeaveRoomRequested?.Invoke(rpcParams.Receive.SenderClientId, this);
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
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

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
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

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void StartGameRpc()
        {
            Debug.Log(
                $"[GAME] Start game request received. " +
                $"ClientId={OwnerClientId} "
            );
            StartGameRequested?.Invoke(OwnerClientId, this);
        }

        [Rpc(SendTo.Server, RequireOwnership =true)]
        public void ChangeModeRpc(
            GameMode gameMode)
        {
            Debug.Log(
                $"[GAME] Change game mode request received. " +
                $"ClientId={OwnerClientId} "
            );
            ChangeGameModeRequested?.Invoke(OwnerClientId, this, gameMode);
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void ChangeMapRpc(MapId mapId)
        {
            Debug.Log(
                $"[MAP] Change map request received. " +
                $"ClientId={OwnerClientId} | MapId={mapId}"
            );

            ChangeMapRequested?.Invoke(
                OwnerClientId,
                this,
                mapId
            );
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void ReturnToLobbyRpc()
        {
            Debug.Log(
                $"[ROOM] Return to lobby requested. ClientId={OwnerClientId}"
            );

            ReturnToLobbyRequested?.Invoke(OwnerClientId, this);
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void ReturnToLobbyAcceptedRpc(RpcParams rpcParams = default)
        {
            if (!IsClient || !IsOwner)
                return;

            Debug.Log("[NETWORK ROOM] Return to lobby accepted.");

            ReturnToLobbyAccepted?.Invoke();
        }
    }
}
