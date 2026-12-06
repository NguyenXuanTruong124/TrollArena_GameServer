
using System.Collections.Generic;
using TrollArena.Server.Gameplay;
using TrollArena.Server.Gift;
using TrollArena.Server.Session;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Item;
using TrollArena.Shared.Player;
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
        [SerializeField] private GiftScoreSystem giftScoreSystem;
        [SerializeField] private ServerMatchManager serverMatchManager;
        [SerializeField] private GiftNetworkBridge giftNetworkBridge;

        private void Awake()
        {
            if (GetComponent<PlayerRestoreCoordinator>() == null) gameObject.AddComponent<PlayerRestoreCoordinator>();
            Debug.Log("[ROOM] RoomRequestHandler Awake.");
        }
        private void OnEnable()
        {
            Debug.Log("[ROOM] RoomRequestHandler enabled.");
            NetworkRoomClient.CreateRoomRequested += HandleCreateRoom;
            NetworkRoomClient.ReconnectRequested += HandleReconnect;
            NetworkRoomClient.SynchronizationAcknowledged += HandleSynchronizationAcknowledged;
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
            roomManager.PlayerTemporarilyDisconnected += HandleTemporaryDisconnect;
            Debug.Log("[ROOM] Room request handler initialized.");
        }

        private void OnDisable()
        {
            NetworkRoomClient.CreateRoomRequested -= HandleCreateRoom;
            NetworkRoomClient.ReconnectRequested -= HandleReconnect;
            NetworkRoomClient.SynchronizationAcknowledged -= HandleSynchronizationAcknowledged;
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
            roomManager.PlayerTemporarilyDisconnected -= HandleTemporaryDisconnect;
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
            session.ResetPermanentLeaveRequest();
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

            if (roomManager.TryGetRoom(roomId, out GameRoom activeRoom) &&
                (activeRoom.RoomState == RoomState.IN_MATCH || activeRoom.RoomState == RoomState.STARTING))
            {
                if (!activeRoom.TryGetOriginalPlayer(session.UserId, out RoomPlayer participant))
                { networkRoomClient.JoinRoomFailedRpc("InvalidParticipant", networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp)); return; }
                var offer = new ReconnectResult { RoomId = activeRoom.RoomId, MatchSessionId = activeRoom.MatchSessionId,
                    FailureReason = participant.ConnectionState == PlayerConnectionState.PermanentlyRemoved ?
                        ReconnectFailureReason.PermanentlyRemoved : ReconnectFailureReason.MatchIdentityRequired };
                RoomManager.ReconnectDiagnostic("MANUAL_REQUEST", participant, $"Phase=JoinOffer | NewClientId={clientId} | AuthenticatedUserId={session.UserId} | Result={offer.FailureReason}");
                networkRoomClient.ReconnectResultRpc(JsonUtility.ToJson(offer), networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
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

            //if (room.RoomState == RoomState.IN_MATCH || room.RoomState == RoomState.STARTING)
            //{
            //    var playerStates = UnityEngine.Object.FindObjectsByType<NetworkPlayerState>(UnityEngine.FindObjectsSortMode.None);
            //    NetworkObject targetPlayerObject = session.PlayerObject;

            //    if (targetPlayerObject == null || !targetPlayerObject.IsSpawned)
            //    {
            //        foreach (var ps in playerStates)
            //        {
            //            if (ps != null && ps.IsSpawned && ps.PlayerId.Value.ToString() == session.PlayerId)
            //            {
            //                targetPlayerObject = ps.NetworkObject;
            //                session.PlayerObject = targetPlayerObject;
            //                break;
            //            }
            //        }
            //    }

            //    if (targetPlayerObject != null && targetPlayerObject.IsSpawned)
            //    {
            //        // 1. Show player's character to the rejoining client
            //        if (!targetPlayerObject.IsNetworkVisibleTo(clientId))
            //        {
            //            targetPlayerObject.NetworkShow(clientId);
            //            Debug.Log($"[ROOM] NetworkShow targetPlayerObject to rejoining ClientId={clientId}");
            //        }

            //        // 2. Transfer ownership to rejoining client
            //        if (targetPlayerObject.OwnerClientId != clientId)
            //        {
            //            targetPlayerObject.ChangeOwnership(clientId);
            //            Debug.Log($"[ROOM] Transferred PlayerObject ownership to new ClientId={clientId}");
            //        }

            //        // Reset input sequence so server immediately accepts new client movement without lag/rejection
            //        targetPlayerObject.GetComponent<NetworkPlayerMovement>()?.ServerResetInputSequence();
            //        targetPlayerObject.GetComponent<ServerPlayerMovement>()?.ServerResetInputSequence();

            //        // 3. Ensure visible to all other players in the room
            //        foreach (var rp in room.Players.Values)
            //        {
            //            if (!targetPlayerObject.IsNetworkVisibleTo(rp.ClientId))
            //            {
            //                targetPlayerObject.NetworkShow(rp.ClientId);
            //            }
            //        }
            //    }
            //    else
            //    {
            //        Debug.LogWarning($"[ROOM] Rejoining player {session.PlayerId} (ClientId={clientId}) but PlayerObject was not found on server. Attempting fallback spawn...");
            //        var spawnSystem = UnityEngine.Object.FindFirstObjectByType<PlayerSpawnSystem>();
            //        if (spawnSystem != null && room.Players.TryGetValue(clientId, out RoomPlayer roomPlayer))
            //        {
            //            targetPlayerObject = spawnSystem.SpawnPlayerForRejoin(room, roomPlayer, session);
            //        }
            //    }

            //    // 4. Show all other players in this room to the rejoining client
            //    foreach (var ps in playerStates)
            //    {
            //        if (ps != null && ps.IsSpawned && ps.NetworkObject != null && ps.NetworkObject != targetPlayerObject)
            //        {
            //            bool isMemberOfRoom = room.Players.ContainsKey(ps.NetworkObject.OwnerClientId);
            //            if (!isMemberOfRoom)
            //            {
            //                foreach (var rp in room.Players.Values)
            //                {
            //                    if (rp.PlayerId == ps.PlayerId.Value.ToString())
            //                    {
            //                        isMemberOfRoom = true;
            //                        break;
            //                    }
            //                }
            //            }

            //            if (isMemberOfRoom && !ps.NetworkObject.IsNetworkVisibleTo(clientId))
            //            {
            //                ps.NetworkObject.NetworkShow(clientId);
            //                Debug.Log($"[ROOM] NetworkShow other player ({ps.PlayerId.Value}) to rejoining ClientId={clientId}");
            //            }
            //        }
            //    }
            if (room.RoomState == RoomState.IN_MATCH ||
    room.RoomState == RoomState.STARTING)
            {
                if (!room.TryGetOriginalPlayer(
                        session.UserId,
                        out RoomPlayer participant))
                {
                    Debug.LogError(
                        $"[REJOIN] Participant not found. " +
                        $"UserId={session.UserId}"
                    );

                    networkRoomClient.JoinRoomFailedRpc(
                        "Match participant not found.",
                        networkRoomClient.RpcTarget.Single(
                            clientId,
                            RpcTargetUse.Temp
                        )
                    );

                    return;
                }

                NetworkObject targetPlayerObject = participant.PlayerObject;

                bool hasCharacter =
                    targetPlayerObject != null &&
                    targetPlayerObject.IsSpawned;

                if (room.RoomState == RoomState.IN_MATCH && !hasCharacter)
                {
                    Debug.LogError(
                        $"[REJOIN] Original character missing. " +
                        $"UserId={session.UserId}"
                    );

                    networkRoomClient.JoinRoomFailedRpc(
                        "Unable to restore original character.",
                        networkRoomClient.RpcTarget.Single(
                            clientId,
                            RpcTargetUse.Temp
                        )
                    );

                    return;
                }

                if (hasCharacter)
                {
                    // 1. Restore session reference
                    session.PlayerObject = targetPlayerObject;

                    // 2. Show original character to reconnecting client
                    if (!targetPlayerObject.IsNetworkVisibleTo(clientId))
                    {
                        targetPlayerObject.NetworkShow(clientId);
                    }

                    // 3. Restore ownership
                    if (targetPlayerObject.OwnerClientId != clientId)
                    {
                        targetPlayerObject.ChangeOwnership(clientId);

                        targetPlayerObject
                            .GetComponent<NetworkPlayerMovement>()
                            ?.ServerResetInputSequence();

                        targetPlayerObject
                            .GetComponent<ServerPlayerMovement>()
                            ?.ServerResetInputSequence();
                    }

                    Debug.Log(
                        $"[REJOIN CHARACTER] Room={room.RoomId} | " +
                        $"UserId={session.UserId} | " +
                        $"ClientId={clientId} | " +
                        $"NetworkObjectId={targetPlayerObject.NetworkObjectId}"
                    );

                    // 4. Ensure character is visible to connected room members
                    foreach (RoomPlayer rp in room.Players.Values)
                    {
                        if (!NetworkManager.Singleton.ConnectedClients
                                .ContainsKey(rp.ClientId))
                        {
                            continue;
                        }

                        if (!targetPlayerObject.IsNetworkVisibleTo(rp.ClientId))
                        {
                            targetPlayerObject.NetworkShow(rp.ClientId);
                        }
                    }
                }

                foreach (RoomPlayer otherParticipant
                         in room.MatchParticipants.Values)
                {
                    if (otherParticipant == participant)
                        continue;

                    if (otherParticipant.ConnectionState ==
                        PlayerConnectionState.PermanentlyRemoved)
                    {
                        continue;
                    }

                    NetworkObject otherPlayerObject =
                        otherParticipant.PlayerObject;

                    if (otherPlayerObject == null ||
                        !otherPlayerObject.IsSpawned)
                    {
                        continue;
                    }

                    if (!otherPlayerObject.IsNetworkVisibleTo(clientId))
                    {
                        otherPlayerObject.NetworkShow(clientId);
                    }
                }
                var allWorldItems = UnityEngine.Object.FindObjectsByType<NetworkWorldItem>(UnityEngine.FindObjectsSortMode.None);
                foreach (var item in allWorldItems)
                {
                    if (item != null && item.NetworkObject != null && item.NetworkObject.IsSpawned)
                    {
                        if (!item.NetworkObject.IsNetworkVisibleTo(clientId))
                        {
                            item.NetworkObject.NetworkShow(clientId);
                        }
                    }
                }

                var allGifts = UnityEngine.Object.FindObjectsByType<NetworkScoringGift>(UnityEngine.FindObjectsSortMode.None);
                foreach (var gift in allGifts)
                {
                    if (gift != null && gift.NetworkObject != null && gift.NetworkObject.IsSpawned)
                    {
                        if (!gift.NetworkObject.IsNetworkVisibleTo(clientId))
                        {
                            gift.NetworkObject.NetworkShow(clientId);
                        }
                    }
                }

                // 6. Chuyển giao điểm số và MatchContext từ oldClientId sang newClientId nếu người chơi Rejoin
                if (room.Players.TryGetValue(clientId, out RoomPlayer rejoiningPlayer))
                {
                    ulong oldClientId = rejoiningPlayer.PreviousClientId;
                    if (oldClientId != 0 && oldClientId != clientId)
                    {
                        if (giftScoreSystem == null) giftScoreSystem = UnityEngine.Object.FindFirstObjectByType<GiftScoreSystem>();
                        if (serverMatchManager == null) serverMatchManager = UnityEngine.Object.FindFirstObjectByType<ServerMatchManager>();

                        if (giftScoreSystem != null)
                        {
                            giftScoreSystem.TransferPlayerScore(oldClientId, clientId, out int transferredScore);
                        }
                        if (serverMatchManager != null)
                        {
                            serverMatchManager.UpdatePlayerClientId(room.RoomId, oldClientId, clientId, rejoiningPlayer);
                        }
                    }
                }

                // 7. Đồng bộ lại toàn bộ điểm số của tất cả người chơi cho toàn bộ Client trong phòng
                if (giftNetworkBridge == null) giftNetworkBridge = UnityEngine.Object.FindFirstObjectByType<GiftNetworkBridge>();
                if (giftScoreSystem == null) giftScoreSystem = UnityEngine.Object.FindFirstObjectByType<GiftScoreSystem>();
                if (giftNetworkBridge != null && giftScoreSystem != null)
                {
                    //List<ulong> roomClientList = new List<ulong>(room.Players.Keys);
                    List<ulong> roomClientList = room.GetConnectedClientIds();
                    foreach (var p in room.Players.Values)
                    {
                        if (giftScoreSystem.TryGetPlayerScore(p.ClientId, out int pScore))
                        {
                            var scoreSnap = new PlayerScoreSnapshot(p.ClientId, pScore);
                            giftNetworkBridge.SyncPlayerScoreRpc(scoreSnap, GiftNetworkBridge.NextStateRevision(), giftNetworkBridge.RpcTarget.Group(roomClientList, RpcTargetUse.Temp));
                        }
                    }
                }
            }

            session.ResetPermanentLeaveRequest();
            networkRoomClient.JoinRoomResultRpc(roomId, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
            BroadcastRoomState(room);
        }

        private void HandleLeaveRoom(
            ulong clientId,
            NetworkRoomClient networkRoomClient)
        {
            if (networkRoomClient == null || networkRoomClient.OwnerClientId != clientId ||
                !networkRoomClient.IsSpawned) return;
            if (!playerSessionManager.TryGetSession(clientId, out PlayerSession session))
            {
                Debug.LogWarning(
                    $"[ROOM] Leave rejected. " +
                    $"Session not found. ClientId={clientId}"
                );
                return;
            }

            if (!roomManager.TryGetRoomByClientId(clientId, out GameRoom previousRoom) ||
                !previousRoom.Players.TryGetValue(clientId, out RoomPlayer leavingPlayer)) return;
            bool permanentMatchLeave = previousRoom.RoomState == RoomState.STARTING ||
                previousRoom.RoomState == RoomState.IN_MATCH;

            if (permanentMatchLeave)
            {
                // Membership/session validation above accepts the request before cleanup callbacks can run.
                leavingPlayer.MarkPermanentlyRemoved();
                FindFirstObjectByType<GiftDepositSystem>()?.CancelDeposit(clientId);
                leavingPlayer.PlayerObject?.GetComponent<TrollArena.Server.Item.ServerMagnetSystem>()?.ServerCancelMagnet();
                leavingPlayer.PlayerObject?.GetComponent<NetworkPlayerPickupController>()?.ServerCancelUncommittedPickup();
                FindFirstObjectByType<PlayerCarrySystem>()?.RemovePermanentlyLeftPlayer(leavingPlayer.GameplayClientId);
                FindFirstObjectByType<PlayerSpawnSystem>()?.CleanupPermanentlyRemovedPlayer(leavingPlayer, session);
                playerSessionManager.TryMarkPermanentLeaveRequested(clientId);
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

            // Khi rời phòng, ẩn toàn bộ nhân vật và vật thể của trận đấu đối với Client này
            // để không bị hiển thị lơ lửng ở màn hình Menu
            var playerStates = UnityEngine.Object.FindObjectsByType<NetworkPlayerState>(UnityEngine.FindObjectsSortMode.None);
            foreach (var ps in playerStates)
            {
                if (ps != null && ps.IsSpawned && ps.NetworkObject != null)
                {
                    if (ps.NetworkObject.IsNetworkVisibleTo(clientId))
                    {
                        ps.NetworkObject.NetworkHide(clientId);
                    }
                }
            }

            var worldItems = UnityEngine.Object.FindObjectsByType<NetworkWorldItem>(UnityEngine.FindObjectsSortMode.None);
            foreach (var item in worldItems)
            {
                if (item != null && item.NetworkObject != null && item.NetworkObject.IsSpawned)
                {
                    if (item.NetworkObject.IsNetworkVisibleTo(clientId))
                    {
                        item.NetworkObject.NetworkHide(clientId);
                    }
                }
            }

            var gifts = UnityEngine.Object.FindObjectsByType<NetworkScoringGift>(UnityEngine.FindObjectsSortMode.None);
            foreach (var gift in gifts)
            {
                if (gift != null && gift.NetworkObject != null && gift.NetworkObject.IsSpawned)
                {
                    if (gift.NetworkObject.IsNetworkVisibleTo(clientId))
                    {
                        gift.NetworkObject.NetworkHide(clientId);
                    }
                }
            }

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
            if (room == null || roomNetworkBridge == null) return;
            List<ulong> connectedClientIds = room.GetConnectedClientIds();

            if (connectedClientIds.Count == 0) return;
            RoomStateSnapshot roomStateSnapshot = room.CreateRoomStateSnapshot();
            //List<ulong> listPlayerIds = new List<ulong>();
            //foreach (RoomPlayerSnapshot roomPlayerSnapshot in roomStateSnapshot.Players)
            //{
            //    listPlayerIds.Add(roomPlayerSnapshot.ClientId);
            //}
            roomNetworkBridge.RoomStateUpdatedRpc(roomStateSnapshot, roomNetworkBridge.RpcTarget.Group(connectedClientIds, RpcTargetUse.Temp));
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
        private void HandleTemporaryDisconnect(
    GameRoom room,
    RoomPlayer participant)
        {
            if (room == null || participant == null)
                return;

            Debug.Log(
                $"[ROOM] Participant temporarily disconnected | " +
                $"Room={room.RoomId} | " +
                $"ClientId={participant.ClientId} | " +
                $"Participants={room.Players.Count} | " +
                $"Online={room.GetConnectedPlayerCount()}"
            );

            BroadcastRoomState(room);
        }
        private void HandleReconnect(ulong clientId, ReconnectRequest request, NetworkRoomClient client)
        {
            if (client == null || client.OwnerClientId != clientId || !client.IsSpawned)
            { RoomManager.ReconnectDiagnostic("MANUAL_REQUEST", detail: $"Phase=ChannelRejected | ActualSender={clientId} | ChannelOwner={client?.OwnerClientId} | ChannelSpawned={client?.IsSpawned} | Request={request?.RequestId} | Mode={request?.Mode}"); return; }
            playerSessionManager.TryGetSession(clientId, out PlayerSession session);
            ReconnectResult result = GetComponent<PlayerRestoreCoordinator>().Prepare(session, request, client);
            RoomManager.ReconnectDiagnostic("MANUAL_REQUEST", detail: $"Phase=PrepareResult | ActualSender={clientId} | AuthenticatedUserId={session?.UserId} | RoomId={request?.RoomId} | MatchSessionId={request?.MatchSessionId} | Request={request?.RequestId} | Mode={request?.Mode} | Accepted={result.Accepted} | Reason={result.FailureReason} | CharacterObjectId={(result.HasCharacter ? result.CharacterObjectId.ToString() : "unavailable")} | Generation={result.ConnectionGeneration} | Revision={result.SynchronizationRevision}");
            client.ReconnectResultRpc(JsonUtility.ToJson(result), client.RpcTarget.Single(clientId, RpcTargetUse.Temp));
            if (result.Accepted && roomManager.TryGetRoom(result.RoomId, out GameRoom room)) BroadcastRoomState(room);
        }
        private void HandleSynchronizationAcknowledged(ulong sender, ReconnectRequest acknowledgement, NetworkRoomClient client)
        {
            if (client == null || !client.IsSpawned || client.OwnerClientId != sender ||
                !playerSessionManager.TryGetSession(sender, out PlayerSession session))
            { DiagnosticAcknowledgementChannelRejection(sender, acknowledgement, client); return; }
            var result = GetComponent<PlayerRestoreCoordinator>().Acknowledge(session, acknowledgement, client);
            if (result != null) client.ReconnectResultRpc(JsonUtility.ToJson(result), client.RpcTarget.Single(sender, RpcTargetUse.Temp));
        }
        private string diagnosticAckChannelFailure;
        private void DiagnosticAcknowledgementChannelRejection(ulong sender, ReconnectRequest ack, NetworkRoomClient client)
        {
            string key = $"{sender}:{ack?.RequestId}:{ack?.ConnectionGeneration}:{ack?.SynchronizationRevision}:{ack?.FinalReceipt}:{client?.IsSpawned}:{client?.OwnerClientId}";
            if (key == diagnosticAckChannelFailure) return;
            diagnosticAckChannelFailure = key;
            string reason = client == null ? "ChannelMissing" : !client.IsSpawned ? "ChannelNotSpawned" : client.OwnerClientId != sender ? "ChannelOwnerMismatch" : "SessionMissing";
            RoomManager.ReconnectDiagnostic(ack?.FinalReceipt == true ? "FINAL_RECEIPT" : "SYNC_ACK", detail: $"Validation=Rejected:{reason} | ActualSender={sender} | ChannelOwner={client?.OwnerClientId} | ChannelSpawned={client?.IsSpawned} | Request={ack?.RequestId} | Generation={ack?.ConnectionGeneration} | Revision={ack?.SynchronizationRevision} | CharacterObjectId={ack?.CharacterObjectId}");
        }
    }
}
