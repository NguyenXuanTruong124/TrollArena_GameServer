
using System.Collections.Generic;
using TrollArena.Server.Gameplay;
using TrollArena.Server.Gift;
using TrollArena.Server.Session;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Item;
using TrollArena.Shared.Network;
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
        private bool TryAuthorizeRoomRequest(ulong clientId, NetworkRoomClient client, string requestedRoomId, out ConnectionPayload payload, out string error)
        {
            payload = null;
            error = null;

            if (client == null || !client.IsSpawned || client.OwnerClientId != clientId)
            {
                error = "InvalidRpcChannel";
                return false;
            }

            if (!playerSessionManager.TryGetAuthorizedPayload(clientId, out payload))
            {
                error = "AuthenticationRequired";
                return false;
            }

            if (string.IsNullOrWhiteSpace(payload.roomId))
            {
                error = "InvalidRoomId";
                return false;
            }

            if (requestedRoomId != null && !string.Equals(payload.roomId.Trim(), requestedRoomId.Trim(), System.StringComparison.OrdinalIgnoreCase))
            {
                error = "RoomMismatch";
                return false;
            }

            return true;
        }
        private void HandleCreateRoom(ulong clientId, NetworkRoomClient networkRoomClient, GameMode gameMode)
        {
            if (!TryAuthorizeRoomRequest(clientId, networkRoomClient, null, out ConnectionPayload payload, out string authorizationError))
            {
                Debug.LogWarning($"[AUTHORIZATION] Create rejected | ClientId={clientId} | Reason={authorizationError}");

                if (networkRoomClient != null && networkRoomClient.IsSpawned && networkRoomClient.OwnerClientId == clientId)
                    networkRoomClient.CreateRoomFailedRpc(authorizationError, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));

                return;
            }

            if (payload.automaticReconnect || !string.IsNullOrEmpty(payload.matchSessionId))
            {
                networkRoomClient.CreateRoomFailedRpc("InvalidConnectionIntent", networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                return;
            }

            if (!roomManager.ValidateConnectionIntent(payload, out authorizationError))
            {
                networkRoomClient.CreateRoomFailedRpc(authorizationError, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                return;
            }
            if (!playerSessionManager.TryGetSession(clientId, out PlayerSession session))
            {
                return;
            }

            if (!roomManager.TryCreateRoom(clientId, session.PlayerId, session.AvatarId, gameMode, out GameRoom room, out string error, session.UserId))
            {
                networkRoomClient.CreateRoomFailedRpc(error, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                return;
            }
            session.ResetPermanentLeaveRequest();
            networkRoomClient.CreateRoomResultRpc(room.RoomId, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
            BroadcastRoomState(room);
        }

        private void HandleJoinRoom(ulong clientId, string roomId, NetworkRoomClient networkRoomClient)
        {
            if (string.IsNullOrWhiteSpace(roomId))
                return;

            if (!TryAuthorizeRoomRequest(clientId, networkRoomClient, roomId, out ConnectionPayload payload, out string authorizationError))
            {
                Debug.LogWarning($"[AUTHORIZATION] Join rejected | ClientId={clientId} | Reason={authorizationError}");

                if (networkRoomClient != null && networkRoomClient.IsSpawned && networkRoomClient.OwnerClientId == clientId)
                    networkRoomClient.JoinRoomFailedRpc(authorizationError, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));

                return;
            }
            if (!playerSessionManager.TryGetSession(clientId, out PlayerSession session)) 
            {
                return;
            }
            roomId = roomId.Trim().ToUpperInvariant();
            if (payload.automaticReconnect)
            {
                networkRoomClient.JoinRoomFailedRpc("UseAuthenticatedRestorePipeline", networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                return;
            }

            if (!roomManager.ValidateConnectionIntent(payload, out authorizationError))
            {
                networkRoomClient.JoinRoomFailedRpc(authorizationError, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                return;
            }
            if (roomManager.TryGetRoom(roomId, out GameRoom activeRoom) && (activeRoom.RoomState == RoomState.IN_MATCH || activeRoom.RoomState == RoomState.STARTING))
            {
                if (!activeRoom.TryGetOriginalPlayer(session.UserId, out RoomPlayer participant))
                { 
                    networkRoomClient.JoinRoomFailedRpc("InvalidParticipant", networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp)); 
                    return; 
                }
                //var offer = new ReconnectResult 
                //{ 
                //    RoomId = activeRoom.RoomId, MatchSessionId = activeRoom.MatchSessionId, FailureReason = participant.ConnectionState == PlayerConnectionState.PermanentlyRemoved ? ReconnectFailureReason.PermanentlyRemoved : ReconnectFailureReason.MatchIdentityRequired 
                //};
                if (!participant.CanRejoin())
                {
                    networkRoomClient.JoinRoomFailedRpc("RejoinUnavailable", networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                    return;
                }

                ReconnectResult offer = new ReconnectResult
                {
                    RoomId = activeRoom.RoomId,
                    MatchSessionId = activeRoom.MatchSessionId,
                    FailureReason = ReconnectFailureReason.MatchIdentityRequired
                };
                RoomManager.ReconnectDiagnostic("MANUAL_REQUEST", participant, $"Phase=JoinOffer | NewClientId={clientId} | AuthenticatedUserId={session.UserId} | Result={offer.FailureReason}");
                networkRoomClient.ReconnectResultRpc(JsonUtility.ToJson(offer), networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                return;
            }
            if (!string.IsNullOrEmpty(payload.matchSessionId))
            {
                networkRoomClient.JoinRoomFailedRpc("MatchUnavailable", networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                return;
            }
            if (!roomManager.TryJoinRoom(clientId,  session.PlayerId,  session.AvatarId, roomId,  out GameRoom room,  out string error, session.UserId))
            {
                networkRoomClient.JoinRoomFailedRpc(error, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                return;
            }
            session.ResetPermanentLeaveRequest();

            Debug.Log($"[ROOM] Join successful | RoomId={room.RoomId} | ClientId={clientId} | Players={room.Players.Count}/{room.MaxPlayers}");

            BroadcastRoomState(room);
            networkRoomClient.JoinRoomResultRpc(room.RoomId, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
            //if (room.RoomState == RoomState.IN_MATCH || room.RoomState == RoomState.STARTING)
            //{
            //    if (!room.TryGetOriginalPlayer(session.UserId, out RoomPlayer participant))
            //    {
            //        networkRoomClient.JoinRoomFailedRpc("Match participant not found.", networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
            //        return;
            //    }

            //    NetworkObject targetPlayerObject = participant.PlayerObject;

            //    bool hasCharacter = targetPlayerObject != null && targetPlayerObject.IsSpawned;

            //    if (room.RoomState == RoomState.IN_MATCH && !hasCharacter)
            //    {
            //        networkRoomClient.JoinRoomFailedRpc("Unable to restore original character.", networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
            //        return;
            //    }

            //    if (hasCharacter)
            //    {
            //        session.PlayerObject = targetPlayerObject;
            //        if (!targetPlayerObject.IsNetworkVisibleTo(clientId))
            //        {
            //            targetPlayerObject.NetworkShow(clientId);
            //        }
            //        if (targetPlayerObject.OwnerClientId != clientId)
            //        {
            //            targetPlayerObject.ChangeOwnership(clientId);

            //            targetPlayerObject
            //                .GetComponent<NetworkPlayerMovement>()
            //                ?.ServerResetInputSequence();

            //            targetPlayerObject
            //                .GetComponent<ServerPlayerMovement>()
            //                ?.ServerResetInputSequence();
            //        }
            //        foreach (RoomPlayer rp in room.Players.Values)
            //        {
            //            if (!NetworkManager.Singleton.ConnectedClients
            //                    .ContainsKey(rp.ClientId))
            //            {
            //                continue;
            //            }

            //            if (!targetPlayerObject.IsNetworkVisibleTo(rp.ClientId))
            //            {
            //                targetPlayerObject.NetworkShow(rp.ClientId);
            //            }
            //        }
            //    }

            //    foreach (RoomPlayer otherParticipant
            //             in room.MatchParticipants.Values)
            //    {
            //        if (otherParticipant == participant)
            //            continue;

            //        if (otherParticipant.ConnectionState ==
            //            PlayerConnectionState.PermanentlyRemoved)
            //        {
            //            continue;
            //        }

            //        NetworkObject otherPlayerObject =
            //            otherParticipant.PlayerObject;

            //        if (otherPlayerObject == null ||
            //            !otherPlayerObject.IsSpawned)
            //        {
            //            continue;
            //        }

            //        if (!otherPlayerObject.IsNetworkVisibleTo(clientId))
            //        {
            //            otherPlayerObject.NetworkShow(clientId);
            //        }
            //    }
            //    var allWorldItems = FindObjectsByType<NetworkWorldItem>(FindObjectsSortMode.None);
            //    foreach (var item in allWorldItems)
            //    {
            //        if (item != null && item.NetworkObject != null && item.NetworkObject.IsSpawned)
            //        {
            //            if (!item.NetworkObject.IsNetworkVisibleTo(clientId))
            //            {
            //                item.NetworkObject.NetworkShow(clientId);
            //            }
            //        }
            //    }

            //    var allGifts = FindObjectsByType<NetworkScoringGift>(FindObjectsSortMode.None);
            //    foreach (var gift in allGifts)
            //    {
            //        if (gift != null && gift.NetworkObject != null && gift.NetworkObject.IsSpawned)
            //        {
            //            if (!gift.NetworkObject.IsNetworkVisibleTo(clientId))
            //            {
            //                gift.NetworkObject.NetworkShow(clientId);
            //            }
            //        }
            //    }
            //    if (room.Players.TryGetValue(clientId, out RoomPlayer rejoiningPlayer))
            //    {
            //        ulong oldClientId = rejoiningPlayer.PreviousClientId;
            //        if (oldClientId != 0 && oldClientId != clientId)
            //        {
            //            if (giftScoreSystem == null) giftScoreSystem = FindFirstObjectByType<GiftScoreSystem>();
            //            if (serverMatchManager == null) serverMatchManager = FindFirstObjectByType<ServerMatchManager>();

            //            if (giftScoreSystem != null)
            //            {
            //                giftScoreSystem.TransferPlayerScore(oldClientId, clientId, out int transferredScore);
            //            }
            //            if (serverMatchManager != null)
            //            {
            //                serverMatchManager.UpdatePlayerClientId(room.RoomId, oldClientId, clientId, rejoiningPlayer);
            //            }
            //        }
            //    }
            //    if (giftNetworkBridge == null) giftNetworkBridge = FindFirstObjectByType<GiftNetworkBridge>();
            //    if (giftScoreSystem == null) giftScoreSystem = FindFirstObjectByType<GiftScoreSystem>();
            //    if (giftNetworkBridge != null && giftScoreSystem != null)
            //    {
            //        List<ulong> roomClientList = room.GetConnectedClientIds();
            //        foreach (var p in room.Players.Values)
            //        {
            //            if (giftScoreSystem.TryGetPlayerScore(p.ClientId, out int pScore))
            //            {
            //                var scoreSnap = new PlayerScoreSnapshot(p.ClientId, pScore);
            //                giftNetworkBridge.SyncPlayerScoreRpc(scoreSnap, GiftNetworkBridge.NextStateRevision(), giftNetworkBridge.RpcTarget.Group(roomClientList, RpcTargetUse.Temp));
            //            }
            //        }
            //    }
            //}
            //session.ResetPermanentLeaveRequest();
            //BroadcastRoomState(room);
            //networkRoomClient.JoinRoomResultRpc(roomId, networkRoomClient.RpcTarget.Single(clientId, RpcTargetUse.Temp));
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
                leavingPlayer.MarkPermanentlyRemoved();
                FindFirstObjectByType<GiftDepositSystem>()?.CancelDeposit(clientId);
                leavingPlayer.PlayerObject?.GetComponent<Item.ServerMagnetSystem>()?.ServerCancelMagnet();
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
                return;
            }
            RoomObjectVisibility.HideUnauthorizedForClient(clientId);
            var playerStates = FindObjectsByType<NetworkPlayerState>(FindObjectsSortMode.None);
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

            var worldItems = FindObjectsByType<NetworkWorldItem>(FindObjectsSortMode.None);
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

            var gifts = FindObjectsByType<NetworkScoringGift>(FindObjectsSortMode.None);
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
            roomNetworkBridge.RoomStateUpdatedRpc(roomStateSnapshot, roomNetworkBridge.RpcTarget.Group(connectedClientIds, RpcTargetUse.Temp));
        }

        private void HandleStartGame(
            ulong clientId,
            NetworkRoomClient networkRoomClient)
        {
            if (!playerSessionManager.TryGetSession(clientId, out PlayerSession session))
            {
                return;
            }
            bool starting = roomManager.TryStartGame(clientId, out GameRoom room);
            if (!starting) 
            {
                return;
            }
            BroadcastRoomState(room);
        }

        private void HandleGameModeChange(
            ulong clientId,
            NetworkRoomClient networkRoomClient,
            GameMode gameMode)
        {
            if(!playerSessionManager.TryGetSession(clientId, out PlayerSession session))
            {
                return;
            }
            bool gameModeChanged = roomManager.TryChangeGameMode(clientId, gameMode, out GameRoom room);
            if (!gameModeChanged) 
            {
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
                return;
            }

            bool mapChanged = roomManager.TryChangeMap(
                clientId,
                mapId,
                out GameRoom room
            );

            if (!mapChanged)
            {
                return;
            }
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
        private void HandleTemporaryDisconnect(GameRoom room, RoomPlayer participant)
        {
            if (room == null || participant == null) return;

            BroadcastRoomState(room);
        }
        private void HandleReconnect(ulong clientId, ReconnectRequest request, NetworkRoomClient client)
        {
            if (client == null || client.OwnerClientId != clientId || !client.IsSpawned)
            { 
                RoomManager.ReconnectDiagnostic("MANUAL_REQUEST", detail: $"Phase=ChannelRejected | ActualSender={clientId} | ChannelOwner={client?.OwnerClientId} | ChannelSpawned={client?.IsSpawned} | Request={request?.RequestId} | Mode={request?.Mode}"); 
                return; 
            }
            if (request == null) return;

            if (!TryAuthorizeRoomRequest(clientId, client, request.RoomId, out ConnectionPayload payload, out string authorizationError))
            {
                Debug.LogWarning($"[AUTHORIZATION] Reconnect rejected | ClientId={clientId} | Reason={authorizationError}");

                ReconnectResult rejected = new ReconnectResult
                {
                    RoomId = request.RoomId,
                    MatchSessionId = request.MatchSessionId,
                    RequestId = request.RequestId,
                    Mode = request.Mode,
                    FailureReason = ReconnectFailureReason.AuthenticationRequired
                };

                client.ReconnectResultRpc(JsonUtility.ToJson(rejected), client.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                return;
            }

            if (payload.automaticReconnect != (request.Mode == ReconnectMode.Auto) || (!string.IsNullOrEmpty(payload.matchSessionId) && payload.matchSessionId != request.MatchSessionId))
            {
                ReconnectResult rejected = new ReconnectResult
                {
                    RoomId = request.RoomId,
                    MatchSessionId = request.MatchSessionId,
                    RequestId = request.RequestId,
                    Mode = request.Mode,
                    FailureReason = ReconnectFailureReason.MatchIdentityRequired
                };

                client.ReconnectResultRpc(JsonUtility.ToJson(rejected), client.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                return;
            }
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
