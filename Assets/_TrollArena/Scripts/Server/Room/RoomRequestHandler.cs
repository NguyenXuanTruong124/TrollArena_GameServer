using TrollArena.Server.Session;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Room
{
    public class RoomRequestHandler : MonoBehaviour
    {
        [SerializeField] private RoomManager roomManager;
        [SerializeField] private PlayerSessionManager playerSessionManager;

        private void Awake()
        {
            Debug.Log("[ROOM] RoomRequestHandler Awake.");
        }
        private void OnEnable()
        {
            Debug.Log("[ROOM] RoomRequestHandler enabled.");
            NetworkRoomClient.CreateRoomRequested += HandleCreateRoom;
            NetworkRoomClient.JoinRoomRequested += HandleJoinRoom;
            NetworkRoomClient.LeaveRoomRequested += HandleLeaveRoom;
            Debug.Log("[ROOM] Room request handler initialized.");
        }

        private void OnDisable()
        {
            NetworkRoomClient.CreateRoomRequested -= HandleCreateRoom;
            NetworkRoomClient.JoinRoomRequested -= HandleJoinRoom;
            NetworkRoomClient.LeaveRoomRequested -= HandleLeaveRoom;
        }

        private void HandleCreateRoom(ulong clientId, NetworkRoomClient networkRoomClient)
        {
            if (!playerSessionManager.TryGetSession(
                    clientId,
                    out PlayerSession session))
            {
                Debug.LogWarning(
                    $"[ROOM] Create rejected. " +
                    $"Session not found. ClientId={clientId}"
                );

                return;
            }

            if (!roomManager.TryCreateRoom(
                    clientId,
                    session.PlayerId,
                    out GameRoom room,
                    out string error))
            {
                Debug.LogWarning(
                    $"[ROOM] Create failed. " +
                    $"ClientId={clientId}, Error={error}"
                );

                return;
            }

            Debug.Log(
                $"[ROOM] Create successful. " +
                $"RoomId={room.RoomId}, " +
                $"ClientId={clientId}"
            );
            networkRoomClient.CreateRoomResultRpc(room.RoomId, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        private void HandleJoinRoom(
            ulong clientId,
            string roomId,
            NetworkRoomClient networkRoomClient)
        {
            if (!playerSessionManager.TryGetSession(clientId, out PlayerSession session)) {
                Debug.LogWarning(
                    $"[ROOM] Join rejected. " +
                    $"Session not found. ClientId={clientId}"
                );
                return;
            }

            if(!roomManager.TryJoinRoom(
                clientId, 
                session.PlayerId, 
                roomId, 
                out GameRoom room, 
                out string error))
            {
                Debug.LogWarning(
                    $"[ROOM] Join failed. " +
                    $"ClientId={clientId}, " +
                    $"RoomId={roomId}, " +
                    $"Error={error}"
                );
                return;
            }

            Debug.Log(
                $"[ROOM] Join successful. " +
                $"RoomId={room.RoomId}, " +
                $"ClientId={clientId}, " +
                $"Players={room.Players.Count}/{room.MaxPlayers}"
            );

            networkRoomClient.JoinRoomResultRpc(roomId, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        private void HandleLeaveRoom(
            ulong clientId,
            NetworkRoomClient networkRoomClient)
        {
            if (!playerSessionManager.TryGetSession(clientId, out PlayerSession session))
            {
                Debug.LogWarning(
                    $"[ROOM] Leave rejected. " +
                    $"Session not found. ClientId={clientId}"
                );
                return;
            }

            if(!roomManager.TryLeaveRoom(
                clientId,
                out string roomId))
            {
                Debug.LogWarning(
                    $"[ROOM] Leave failed. " +
                    $"ClientId={clientId}, " +
                    $"RoomId={roomId}"
                );
                return;
            }
            Debug.Log(
                $"[ROOM] Leave successful. " +
                $"RoomId={roomId}, " +
                $"ClientId={clientId}"            
            );
            networkRoomClient.LeaveRoomResultRpc(networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));

        }
    }
}
