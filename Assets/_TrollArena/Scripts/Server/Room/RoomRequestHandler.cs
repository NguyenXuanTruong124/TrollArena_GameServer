
using System.Collections.Generic;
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
        [SerializeField] private RoomNetworkBridge roomNetworkBridge;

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
            NetworkRoomClient.SetPlayerReadyRequested += HandleSetPlayerReady;
            NetworkRoomClient.StartGameRequested += HandleStartGame;
            NetworkRoomClient.ChangeGameModeRequested += HandleGameModeChange;
            NetworkRoomClient.ChangeMapRequested += HandleMapChange;
            roomManager.RoomStateChanged += HandleRoomStateChange;
            NetworkRoomClient.ReturnToLobbyRequested += HandleReturnToLobby;
            NetworkRoomClient.UpdateAvatarRequested += HandleUpdateAvatar;
            playerSessionManager.PlayerSessionRemoved += HandlePlayerDisconnected;
            Debug.Log("[ROOM] Room request handler initialized.");
        }

        private void OnDisable()
        {
            NetworkRoomClient.CreateRoomRequested -= HandleCreateRoom;
            NetworkRoomClient.JoinRoomRequested -= HandleJoinRoom;
            NetworkRoomClient.LeaveRoomRequested -= HandleLeaveRoom;
            NetworkRoomClient.SetPlayerReadyRequested -= HandleSetPlayerReady;
            NetworkRoomClient.StartGameRequested -= HandleStartGame;    
            NetworkRoomClient.ChangeGameModeRequested -= HandleGameModeChange;
            NetworkRoomClient.ChangeMapRequested -= HandleMapChange;
            NetworkRoomClient.ReturnToLobbyRequested -= HandleReturnToLobby;
            NetworkRoomClient.UpdateAvatarRequested -= HandleUpdateAvatar;
            playerSessionManager.PlayerSessionRemoved -= HandlePlayerDisconnected;
            roomManager.RoomStateChanged -= HandleRoomStateChange;
        }

        private void HandleUpdateAvatar(ulong clientId, string avatarId)
        {
            playerSessionManager.UpdateSessionAvatar(clientId, avatarId);

            if (roomManager.TryGetPlayerRoom(clientId, out GameRoom room))
            {
                if (room.players.TryGetValue(clientId, out RoomPlayer player))
                {
                    player.SetAvatarId(avatarId);
                    BroadcastRoomState(room);
                }
            }
        }

        private void HandleCreateRoom(ulong clientId, NetworkRoomClient networkRoomClient, GameMode gameMode)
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
                    session.AvatarId,
                    gameMode,
                    out GameRoom room,
                    out string error,
                    session.UserId))
            {
                networkRoomClient.CreateRoomFailedRpc(error, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                Debug.LogWarning(
                    $"[ROOM] Create failed. " +
                    $"ClientId={clientId}, Error={error}"
                );

                return;
            }
            Debug.Log(
                $"[ROOM] Create successful. " +
                $"RoomId={room.RoomId}, " +
                $"ClientId={clientId}" + 
                $"GameMode={gameMode}"
            );
            networkRoomClient.CreateRoomResultRpc(room.RoomId, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
            BroadcastRoomState(room);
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
                session.AvatarId,
                roomId, 
                out GameRoom room, 
                out string error,
                session.UserId))
            {
                networkRoomClient.JoinRoomFailedRpc(error, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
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

            if (room.RoomState == RoomState.IN_MATCH && session.PlayerObject != null && session.PlayerObject.IsSpawned)
            {
                if (session.PlayerObject.OwnerClientId != clientId)
                {
                    session.PlayerObject.ChangeOwnership(clientId);
                    Debug.Log($"[ROOM] Transferred PlayerObject ownership to new ClientId={clientId}");
                }
            }

            networkRoomClient.JoinRoomResultRpc(roomId, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
            BroadcastRoomState(room);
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
                out string roomId,
                out GameRoom room))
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
            if(room == null)
            {
                return;
            }
            BroadcastRoomState(room);
        }

        private void HandleSetPlayerReady(
            ulong clientId,
            bool isReady,
            NetworkRoomClient networkRoomClient)
        {
            if (!playerSessionManager.TryGetSession(clientId, out PlayerSession session))
            {
                Debug.LogWarning(
                    $"[STATE] Set ready rejected. " +
                    $"Session not found. ClientId={clientId}"
                );
                return;
            }
            if (!roomManager.TrySetPlayerReady(clientId, isReady, out GameRoom room))
            {
                Debug.LogWarning(
                    $"[STATE] Set ready rejected. " +
                    $"ClientId={clientId}"
                );
                return;
            }
            Debug.Log(
                    $"[STATE] Set ready successful. " +
                    $"ClientId={clientId}" +
                    $"IsReady={isReady}"
            );
            networkRoomClient.SetPlayerReadyResultRpc(isReady, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
            BroadcastRoomState(room);
        }

        public void SetRoomNetworkBridge(RoomNetworkBridge roomNetworkBridge)
        {
            this.roomNetworkBridge = roomNetworkBridge;
        }

        private void BroadcastRoomState(GameRoom room)
        {
            RoomStateSnapshot roomStateSnapshot = room.CreateRoomStateSnapshot();
            List<ulong> listPlayerIds = new List<ulong>();
            foreach (RoomPlayerSnapshot roomPlayerSnapshot in roomStateSnapshot.Players)
            {
                listPlayerIds.Add(roomPlayerSnapshot.ClientId);
            }
            roomNetworkBridge.RoomStateUpdatedRpc(roomStateSnapshot, roomNetworkBridge.RpcTarget.Group(listPlayerIds, RpcTargetUse.Temp));
        }

        private void HandleStartGame(
            ulong clientId,
            NetworkRoomClient networkRoomClient)
        {
            if (!playerSessionManager.TryGetSession(clientId, out PlayerSession session))
            {
                Debug.LogWarning(
                    $"[START GAME] Start game rejected. " +
                    $"Session not found. ClientId={clientId}"
                );
                return;
            }
            bool starting = roomManager.TryStartGame(clientId, out GameRoom room);
            if (!starting) 
            {
                Debug.LogWarning(
                $"[START GAME] Start game failed. " +
                $"Failed at TryStartGame " +
                $"ClientId={clientId}"
            );
                return;
            }
            Debug.Log(
                $"[START GAME] Start game successful. " +
                $"ClientId={clientId}"
            );
            BroadcastRoomState(room);
        }

        private void HandleGameModeChange(
            ulong clientId,
            NetworkRoomClient networkRoomClient,
            GameMode gameMode)
        {
            if(!playerSessionManager.TryGetSession(clientId, out PlayerSession session))
            {
                Debug.LogWarning(
                    $"[GAME MODE] Change game mode rejected. " +
                    $"Session not found. ClientId={clientId}"
                );
                return;
            }
            bool gameModeChanged = roomManager.TryChangeGameMode(clientId, gameMode, out GameRoom room);
            if (!gameModeChanged) 
            {
                Debug.LogWarning(
                $"[GAME MODE] Change game mode failed. " +
                $"Failed at TryChangeGameMode " +
                $"ClientId={clientId}"
                );
                return;
            }
            BroadcastRoomState(room);
        }

        private void HandleMapChange(
            ulong clientId,
            NetworkRoomClient networkRoomClient,
            MapId mapId)
        {
            if (!playerSessionManager.TryGetSession(clientId, out _))
            {
                Debug.LogWarning(
                    $"[MAP] Change map rejected. " +
                    $"Session not found. ClientId={clientId}"
                );
                return;
            }

            bool mapChanged = roomManager.TryChangeMap(
                clientId,
                mapId,
                out GameRoom room
            );

            if (!mapChanged)
            {
                Debug.LogWarning(
                    $"[MAP] Change map rejected. " +
                    $"ClientId={clientId}, MapId={mapId}"
                );
                return;
            }

            Debug.Log(
                $"[MAP] Map changed successfully. " +
                $"Room={room.RoomId}, MapId={room.SelectedMapId}"
            );
        }


        private void HandleRoomStateChange(
            GameRoom room)
        {
            if (room == null) return;
            BroadcastRoomState(room);
        }
        private void HandleReturnToLobby(
            ulong clientId,
            NetworkRoomClient networkRoomClient)
        {
            if (!playerSessionManager.TryGetSession(clientId, out _)) return;

            if (!roomManager.TryRequestReturnToLobby(clientId, out GameRoom room))
            {
                Debug.LogWarning(
                    $"[ROOM] Return to lobby rejected. ClientId={clientId}"
                );
                return;
            }
            networkRoomClient.ReturnToLobbyAcceptedRpc(networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
            Debug.Log(
                $"[ROOM] Return to lobby acknowledged. RoomId={room.RoomId}, ClientId={clientId}"
            );
        }
        private void HandlePlayerDisconnected(ulong clientId)
        {
            if (!roomManager.TryLeaveRoom(
                clientId,
                out string roomId,
                out GameRoom room))
            {
                return;
            }

            Debug.Log(
                $"[ROOM] Disconnected player removed. " +
                $"ClientId={clientId}, RoomId={roomId}"
            );
            if (room != null)
            {
                BroadcastRoomState(room);
            }
        }
    }
}
