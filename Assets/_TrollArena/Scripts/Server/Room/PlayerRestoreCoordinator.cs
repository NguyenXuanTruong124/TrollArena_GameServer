using System;
using System.Collections.Generic;
using System.Linq;
using TrollArena.Server.Gift;
using TrollArena.Server.Gameplay;
using TrollArena.Server.Session;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;
using TrollArena.Server.Item;
using TrollArena.Shared.Gift;

namespace TrollArena.Server.Room
{
    public sealed class PlayerRestoreCoordinator : MonoBehaviour
    {
        private readonly Dictionary<RoomPlayer, uint> reservations = new();
        private readonly Dictionary<RoomPlayer, ReconnectResult> synchronizations = new();
        private readonly Dictionary<RoomPlayer, NetworkRoomClient> channels = new();
        private readonly Dictionary<RoomPlayer, ReconnectResult> completed = new();
        private readonly Dictionary<RoomPlayer, NetworkRoomClient> completionChannels = new();
        private readonly HashSet<RoomPlayer> completionReceipts = new();
        private RoomManager Rooms => RoomManager.Instance;
        private readonly Dictionary<string, string> diagnosticAcknowledgements = new();
        private void DiagnosticAck(PlayerSession session, ReconnectRequest ack, RoomPlayer player, string result)
        {
            string identity = $"{session?.ClientId}:{ack?.RequestId}:{ack?.ConnectionGeneration}:{ack?.FinalReceipt}";
            string key = $"{ack?.SynchronizationRevision}:{result}";
            if (diagnosticAcknowledgements.TryGetValue(identity, out string previous) && previous == key) return;
            if (diagnosticAcknowledgements.Count > 128) diagnosticAcknowledgements.Clear();
            diagnosticAcknowledgements[identity] = key;
            RoomManager.ReconnectDiagnostic(ack?.FinalReceipt == true ? "FINAL_RECEIPT" : "SYNC_ACK", player,
                $"ActualSender={session?.ClientId} | AuthenticatedUserId={session?.UserId} | RequestRoom={ack?.RoomId} | RequestMatch={ack?.MatchSessionId} | Request={ack?.RequestId} | AckGeneration={ack?.ConnectionGeneration} | Revision={ack?.SynchronizationRevision} | AckCharacterObjectId={ack?.CharacterObjectId} | Validation={result}");
        }
        private static string DiagnosticSnapshotFailure(ReconnectResult snapshot, ReconnectRequest ack, PlayerSession session, RoomPlayer player)
        {
            if (!snapshot.Accepted) return "SnapshotNotAccepted";
            if (snapshot.Stage != ReconnectStage.Prepared) return "SnapshotNotPrepared";
            if (!snapshot.RequiresSynchronization) return "SynchronizationNotRequired";
            if (ack == null) return "AcknowledgementMissing";
            if (ack.FinalReceipt) return "PrematureFinalReceipt";
            double now = NetworkManager.Singleton.ServerTime.Time;
            if (snapshot.Mode != ReconnectMode.Manual && now >= snapshot.ReconnectDeadline) return "ReconnectDeadlineExpired";
            if (now >= snapshot.RestoreDeadline) return "RestoreDeadlineExpired";
            if (snapshot.RoomState != RoomState.STARTING && snapshot.RoomState != RoomState.IN_MATCH) return "SnapshotMatchNotActive";
            if (string.IsNullOrEmpty(session.UserId) || session.UserId != player.UserId) return "AuthenticatedIdentityMismatch";
            if (session.ClientId != snapshot.TransportClientId) return "TransportClientMismatch";
            if (ack.RoomId != snapshot.RoomId || ack.MatchSessionId != snapshot.MatchSessionId) return "RoomOrMatchMismatch";
            if (ack.RequestId != snapshot.RequestId) return "RequestMismatch";
            if (ack.ConnectionGeneration != snapshot.ConnectionGeneration) return "GenerationMismatch";
            if (ack.Mode != snapshot.Mode) return "ModeMismatch";
            if (ack.SynchronizationRevision != snapshot.SynchronizationRevision) return "RevisionMismatch";
            if (!snapshot.HasCharacter || ack.CharacterObjectId != snapshot.CharacterObjectId) return "CharacterIdentityMismatch";
            if (string.IsNullOrEmpty(snapshot.StateFingerprint) || ack.StateFingerprint != snapshot.StateFingerprint) return "FingerprintMismatch";
            return "OtherSnapshotValidationFailure";
        }
        private string DiagnosticCompletionReceiptFailure(RoomPlayer player, ReconnectRequest ack, PlayerSession session, NetworkRoomClient channel)
        {
            if (!completed.TryGetValue(player, out ReconnectResult confirmation)) return "CompletionMissing";
            if (!player.IsConnected) return "ParticipantNotConnected";
            if (player.ConnectionGeneration != confirmation.ConnectionGeneration) return "CompletionGenerationMismatch";
            if (!completionChannels.TryGetValue(player, out NetworkRoomClient expected) || expected != channel) return "CompletionChannelMismatch";
            if (player.PlayerObject == null || !player.PlayerObject.IsSpawned) return "OriginalCharacterMissing";
            if (player.PlayerObject.NetworkObjectId != confirmation.CharacterObjectId) return "CompletionCharacterMismatch";
            if (player.PlayerObject.OwnerClientId != session.ClientId) return "CompletionOwnerMismatch";
            if (string.IsNullOrEmpty(session.UserId) || session.UserId != player.UserId) return "AuthenticatedIdentityMismatch";
            if (session.ClientId != confirmation.TransportClientId) return "ReceiptTransportMismatch";
            if (ack.RoomId != confirmation.RoomId || ack.MatchSessionId != confirmation.MatchSessionId) return "ReceiptRoomOrMatchMismatch";
            if (ack.RequestId != confirmation.RequestId) return "ReceiptRequestMismatch";
            if (ack.ConnectionGeneration != confirmation.ConnectionGeneration) return "ReceiptGenerationMismatch";
            if (ack.Mode != confirmation.Mode) return "ReceiptModeMismatch";
            if (ack.SynchronizationRevision != confirmation.SynchronizationRevision) return "ReceiptRevisionMismatch";
            if (!confirmation.HasCharacter || ack.CharacterObjectId != confirmation.CharacterObjectId) return "ReceiptCharacterMismatch";
            if (string.IsNullOrEmpty(confirmation.StateFingerprint) || ack.StateFingerprint != confirmation.StateFingerprint) return "ReceiptFingerprintMismatch";
            return "OtherCompletionReceiptMismatch";
        }
        public ReconnectResult Prepare(PlayerSession session, ReconnectRequest request, NetworkRoomClient channel)
        {
            RoomManager.ReconnectDiagnostic("MANUAL_REQUEST", detail: $"Phase=Received | AuthenticatedUserId={session?.UserId} | NewClientId={session?.ClientId} | RoomId={request?.RoomId} | MatchSessionId={request?.MatchSessionId} | Request={request?.RequestId} | Mode={request?.Mode}");
            var result = new ReconnectResult 
            { 
                FailureReason = ReconnectFailureReason.AuthenticationRequired 
            };
            if (session == null || request == null || string.IsNullOrEmpty(session.UserId) ||
                channel == null || !channel.IsSpawned || channel.OwnerClientId != session.ClientId ||
                !NetworkManager.Singleton.ConnectedClients.ContainsKey(session.ClientId)) return result;
            result.RoomId = request.RoomId; result.MatchSessionId = request.MatchSessionId;
            result.RequestId = request.RequestId;
            result.Mode = request.Mode;
            if (Rooms == null || !Rooms.TryGetRoom(request.RoomId, out GameRoom room) || room.MatchSessionId != request.MatchSessionId)
            { 
                result.FailureReason = ReconnectFailureReason.MatchNotFound; 
                return result; 
            }
            if (room.RoomState != RoomState.STARTING && room.RoomState != RoomState.IN_MATCH)
            { 
                result.FailureReason = ReconnectFailureReason.MatchEnded; 
                return result; 
            }
            if (!room.TryGetOriginalPlayer(session.UserId, out RoomPlayer player))
            { 
                result.FailureReason = ReconnectFailureReason.InvalidParticipant; 
                return result; 
            }
            RoomManager.ReconnectDiagnostic("MANUAL_REQUEST", player, $"Phase=ParticipantResolved | NewClientId={session.ClientId} | Request={request.RequestId} | Mode={request.Mode}");
            result.ReconnectDeadline = player.ReconnectDeadline;
            if (player.ConnectionState == PlayerConnectionState.PermanentlyRemoved)
            { 
                result.FailureReason = ReconnectFailureReason.PermanentlyRemoved; 
                return result; 
            }
            if (reservations.ContainsKey(player) || player.ConnectionState == PlayerConnectionState.Restoring)
            { 
                result.FailureReason = ReconnectFailureReason.RestoreInProgress; 
                return result; 
            }
            if (player.IsConnected || NetworkManager.Singleton.ConnectedClients.ContainsKey(player.ClientId))
            { 
                result.FailureReason = ReconnectFailureReason.DuplicateConnection; 
                return result; 
            }
            double now = NetworkManager.Singleton.ServerTime.Time;
            if (!Enum.IsDefined(typeof(ReconnectMode), request.Mode) || !(request.Mode == ReconnectMode.Manual ? player.CanRejoin() : player.CanReconnect(now)))
            { 
                result.FailureReason = ReconnectFailureReason.DeadlineExpired; 
                return result; 
            }
            if (room.RoomState == RoomState.IN_MATCH && (player.PlayerObject == null || !player.PlayerObject.IsSpawned))
            { 
                result.FailureReason = ReconnectFailureReason.MissingCharacter; 
                return result; 
            }
            var carry = FindFirstObjectByType<PlayerCarrySystem>();
            var scores = FindFirstObjectByType<GiftScoreSystem>();
            var matches = FindFirstObjectByType<ServerMatchManager>();
            ulong source = player.GameplayClientId;
            if (!Rooms.CanRemap(room, player, session.ClientId) || carry == null || scores == null || matches == null ||
                !carry.CanTransferCarryState(source, session.ClientId) || !scores.CanTransferPlayerScore(source, session.ClientId) ||
                (room.RoomState == RoomState.IN_MATCH && !matches.TryGetMatch(room.RoomId, out _)) ||
                (matches.TryGetMatch(room.RoomId, out MatchContext context) &&
                    (context.MatchSessionId != room.MatchSessionId || !context.CanRemap(source, session.ClientId))))
            { 
                result.FailureReason = ReconnectFailureReason.StateCollision; 
                return result; 
            }
            if (!Rooms.ReconnectLifecycleEnabled)
            { 
                result.FailureReason = ReconnectFailureReason.SynchronizationUnavailable; 
                return result; 
            }
            ulong oldTransport = player.ClientId;
            if (!player.TryBeginRestore(session.ClientId, now, request.Mode == ReconnectMode.Manual))
            { 
                result.FailureReason = ReconnectFailureReason.RestoreInProgress; 
                return result; 
            }
            uint generation = player.ConnectionGeneration;
            reservations.Add(player, generation);
            completed.Remove(player); completionChannels.Remove(player);
            completionReceipts.Remove(player);
            bool carryMoved = false, scoreMoved = false, contextMoved = false, mappingMoved = false, committed = false;
            try
            {
                if (!carry.TryTransferCarryState(source, session.ClientId)) throw new InvalidOperationException();
                carryMoved = source != session.ClientId;
                if (!scores.TransferPlayerScore(source, session.ClientId, out _)) throw new InvalidOperationException();
                scoreMoved = source != session.ClientId;
                matches.UpdatePlayerClientId(room.RoomId, source, session.ClientId, player);
                contextMoved = source != session.ClientId;
                Rooms.RemapParticipant(room, player, oldTransport, session.ClientId);
                mappingMoved = true;
                player.CommitGameplayIdentity(session.ClientId);
                committed = true;
                session.PlayerObject = player.PlayerObject;
                if (player.PlayerObject != null && player.PlayerObject.IsSpawned)
                {
                    foreach (RoomPlayer other in room.MatchParticipants.Values)
                    {
                        if (other.PlayerObject == null ||
                            !other.PlayerObject.IsSpawned ||
                            other.ConnectionState ==
                                PlayerConnectionState.PermanentlyRemoved)
                            continue;

                        NetworkObject obj = other.PlayerObject;

                        if (RoomObjectVisibility.CanObserve(
                                Rooms, room, session.ClientId) &&
                            obj.CheckObjectVisibility != null &&
                            obj.CheckObjectVisibility(session.ClientId) &&
                            !obj.IsNetworkVisibleTo(session.ClientId))
                        {
                            obj.NetworkShow(session.ClientId);
                        }
                    }
                    player.PlayerObject.GetComponent<NetworkPlayerMovement>()?.ServerSuspendConnectionInput();
                    player.PlayerObject.GetComponent<ServerPlayerMovement>()?.ServerResetInputSequence();
                    carry.RefreshCarryWeight(session.ClientId);
                }
                RoomObjectVisibility.ShowAuthorizedForClient(session.ClientId);
                FindFirstObjectByType<ScoringGiftSpawnSystem>()?.ShowRoomToClient(room.RoomId, session.ClientId);
                FindFirstObjectByType<ServerItemSpawnSystem>()?.ShowRoomToClient(room.RoomId, session.ClientId);
                result.Accepted = true; result.RequiresSynchronization = true;
                result.ConnectionGeneration = generation; result.FailureReason = ReconnectFailureReason.None;
                result = Capture(room, player, result);
                result.SynchronizationRevision = GiftNetworkBridge.NextStateRevision();
                synchronizations[player] = result;
                channels[player] = channel;
                Debug.Log($"[RESTORE] Prepared | Request={result.RequestId} | Generation={generation} | Revision={result.SynchronizationRevision}");
                RoomManager.ReconnectDiagnostic("PREPARED", player, $"OldClientId={oldTransport} | NewClientId={session.ClientId} | GameplayClientIdBefore={source} | GameplayClientIdAfter={player.GameplayClientId} | Request={result.RequestId} | Revision={result.SynchronizationRevision} | SessionCharacterObjectId={session.PlayerObject?.NetworkObjectId} | SameCharacterReference={session.PlayerObject == player.PlayerObject} | VisibleToNewClient={player.PlayerObject?.IsNetworkVisibleTo(session.ClientId)} | Mode={result.Mode}");
            }
            catch (Exception exception)
            {
                if (!committed)
                {
                    if (mappingMoved) Rooms.RemapParticipant(room, player, session.ClientId, oldTransport);
                    if (contextMoved) matches.UpdatePlayerClientId(room.RoomId, session.ClientId, source, player);
                    if (scoreMoved) scores.TransferPlayerScore(session.ClientId, source, out _);
                    if (carryMoved) carry.TryTransferCarryState(session.ClientId, source);
                    player.UpdateClientId(oldTransport);
                }
                session.PlayerObject = null;
                Debug.LogError($"[RESTORE] Preparation interrupted: {exception.GetType().Name}");
                Interrupt(player, generation);
                RoomObjectVisibility.HideUnauthorizedForClient(session.ClientId);
                result.Accepted = false;
                result.RequiresSynchronization = false;

                result.FailureReason = ReconnectFailureReason.RestoreFailed;
            }
            return result;
        }

        private ReconnectResult Capture(GameRoom room, RoomPlayer player, ReconnectResult previous)
        {
            var result = new ReconnectResult {
                Accepted = true, RequiresSynchronization = true, RequestId = previous.RequestId,
                Mode = previous.Mode,
                RoomId = room.RoomId, MatchSessionId = room.MatchSessionId, TransportClientId = player.ClientId,
                ConnectionGeneration = player.ConnectionGeneration, SynchronizationRevision = previous.SynchronizationRevision,
                ReconnectDeadline = player.ReconnectDeadline, RestoreDeadline = player.RestoreStartedAt + Rooms.RestoreTimeout,
                DisconnectedAt = player.DisconnectedAt,
                CapturedServerTime = NetworkManager.Singleton.ServerTime.Time, RoomState = room.RoomState,
                GameMode = room.GameMode, Map = room.SelectedMapId, Team = (int)player.PlayerTeam,
                MatchStartTime = room.MatchStartTime, MatchEndTime = room.MatchEndTime
            };
            var character = player.PlayerObject;
            result.HasCharacter = character != null && character.IsSpawned;
            if (result.HasCharacter)
            {
                result.CharacterObjectId = character.NetworkObjectId;
                result.StateFingerprint = character.GetComponent<NetworkPlayerState>()?.GetReconnectFingerprint();
                result.Position = character.transform.position; result.Rotation = character.transform.rotation;
                result.VerticalVelocity = character.GetComponent<ServerPlayerMovement>()?.ReconnectVerticalVelocity ?? 0;
                var movement = character.GetComponent<NetworkPlayerMovement>();
                result.RespawnEpoch = movement != null ? movement.RespawnEpoch : 0;
                result.WaitingForRespawnAck = movement != null && movement.IsWaitingForRespawnAck;
                result.MovementEpoch = movement != null ? movement.MovementEpoch : 0;
                result.ForcedMovementLocked = movement != null && movement.IsForcedMovementLocked;
            }
            result.VisibleObjectIds = NetworkManager.Singleton.SpawnManager.SpawnedObjectsList
                .Where(obj => obj != null && obj.IsSpawned && obj.IsNetworkVisibleTo(player.ClientId) &&
                    (obj.GetComponent<NetworkPlayerState>() != null || obj.GetComponent<TrollArena.Shared.Gift.NetworkScoringGift>() != null ||
                     obj.GetComponent<TrollArena.Shared.Item.NetworkWorldItem>() != null || obj.GetComponent<TrollArena.Shared.Item.NetworkAutoPickup>() != null))
                .Select(obj => obj.NetworkObjectId).OrderBy(id => id).ToArray();
            // Keep a shrinking initial visibility fence. New spawns use NGO live replication.
            if (previous.VisibleObjectIds != null)
                result.VisibleObjectIds = result.VisibleObjectIds.Where(id =>
                    previous.VisibleObjectIds.Contains(id) || (result.HasCharacter && id == result.CharacterObjectId)).ToArray();
            var carry = FindFirstObjectByType<PlayerCarrySystem>();
            var gifts = carry != null && carry.TryGetReconnectCarryState(player.GameplayClientId, out var state) ?
                state.Gifts.ToArray() : Array.Empty<CarriedGift>();
            result.GiftIds = gifts.Select(gift => gift.GiftId).ToArray();
            result.GiftTypes = gifts.Select(gift => (int)gift.GiftType).ToArray();
            result.GiftWeights = gifts.Select(gift => gift.Weight).ToArray();
            var members = room.MatchParticipants.Values.OrderBy(member => member.ClientId).ToArray();
            var scores = FindFirstObjectByType<GiftScoreSystem>();
            result.ScoreClientIds = members.Select(member => member.ClientId).ToArray();
            result.Scores = members.Select(member => scores != null && scores.TryGetPlayerScore(member.GameplayClientId, out int score) ? score : 0).ToArray();
            if (scores != null)
            {
                scores.TryGetTeamScore(room, TrollArena.Shared.Player.PlayerTeam.TEAM_A, out result.TeamAScore);
                scores.TryGetTeamScore(room, TrollArena.Shared.Player.PlayerTeam.TEAM_B, out result.TeamBScore);
                scores.GetReconnectCombo(player.GameplayClientId, out result.ComboCount, out result.LastDepositTime, out result.ComboWindow);
            }
            var hotspot = FindFirstObjectByType<TrollArena.Server.Spawn.ServerHotspotController>();
            result.HotspotPhase = hotspot != null ? hotspot.CurrentPhase : 0;
            //result.SynchronizationRevision = TrollArena.Shared.Gift.GiftNetworkBridge.NextStateRevision();
            return result;
        }

        public ReconnectResult Acknowledge(PlayerSession session, ReconnectRequest ack, NetworkRoomClient channel)
        {
            if (session == null || ack == null || channel == null || channel.OwnerClientId != session.ClientId)
            { DiagnosticAck(session, ack, null, "Rejected:" + (session == null ? "SessionMissing" : ack == null ? "AcknowledgementMissing" : channel == null ? "ChannelMissing" : "ChannelOwnerMismatch")); return null; }
            if (!Rooms.TryGetRoom(ack.RoomId, out GameRoom room) || room.MatchSessionId != ack.MatchSessionId)
            { DiagnosticAck(session, ack, null, "Rejected:" + (room == null ? "RoomMissing" : "MatchSessionMismatch")); return null; }
            if (room.RoomState != RoomState.STARTING && room.RoomState != RoomState.IN_MATCH)
            { DiagnosticAck(session, ack, null, "Rejected:MatchNotActive"); return null; }
            if (!room.TryGetOriginalPlayer(session.UserId, out RoomPlayer player) || player.ClientId != session.ClientId)
            { DiagnosticAck(session, ack, player, "Rejected:" + (player == null ? "OriginalParticipantMissing" : "ParticipantClientMismatch")); return null; }
            if (!NetworkManager.Singleton.ConnectedClients.ContainsKey(session.ClientId))
            { DiagnosticAck(session, ack, player, "Rejected:TransportNotConnected"); return null; }
            if (completed.TryGetValue(player, out ReconnectResult confirmation) && player.IsConnected &&
                player.ConnectionGeneration == confirmation.ConnectionGeneration &&
                completionChannels.TryGetValue(player, out NetworkRoomClient completionChannel) && completionChannel == channel &&
                player.PlayerObject != null && player.PlayerObject.IsSpawned &&
                player.PlayerObject.NetworkObjectId == confirmation.CharacterObjectId && player.PlayerObject.OwnerClientId == session.ClientId &&
                confirmation.MatchesIdentity(ack, session.ClientId, session.UserId, player.UserId))
            {
                if (!completionReceipts.Contains(player) && NetworkManager.Singleton.ServerTime.Time >= confirmation.RestoreDeadline)
                { DiagnosticAck(session, ack, player, "Rejected:FinalReceiptDeadlineExpired"); RecoverUnconfirmedCompletion(session); NetworkManager.Singleton.DisconnectClient(session.ClientId); return null; }
                if (ack.FinalReceipt)
                {
                    bool diagnosticFirstReceipt = !completionReceipts.Contains(player);
                    bool? diagnosticSuspendedBefore = player.PlayerObject?.GetComponent<NetworkPlayerMovement>()?.ConnectionInputSuspended;
                    if (diagnosticFirstReceipt) DiagnosticAck(session, ack, player, "Accepted:BeforeInputRelease");
                    if (completionReceipts.Add(player))
                        Debug.Log($"[RESTORE] ReceiptConfirmed | Request={confirmation.RequestId} | Generation={confirmation.ConnectionGeneration}");
                    confirmation.Stage = ReconnectStage.ReceiptConfirmed;
                    player.PlayerObject?.GetComponent<NetworkPlayerMovement>()?.ServerResumeConnectionInput();
                    if (diagnosticFirstReceipt)
                        RoomManager.ReconnectDiagnostic("RECEIPT_CONFIRMED", player, $"Stage=ReceiptConfirmed | ActualSender={session.ClientId} | Request={confirmation.RequestId} | Revision={confirmation.SynchronizationRevision} | InputSuspendedBefore={diagnosticSuspendedBefore} | InputSuspendedAfter={player.PlayerObject?.GetComponent<NetworkPlayerMovement>()?.ConnectionInputSuspended}");
                }
                return confirmation;
            }
            if (ack.FinalReceipt)
            { DiagnosticAck(session, ack, player, "Rejected:" + DiagnosticCompletionReceiptFailure(player, ack, session, channel)); return null; }
            if (!synchronizations.TryGetValue(player, out ReconnectResult snapshot))
            { DiagnosticAck(session, ack, player, "Rejected:SynchronizationMissing"); return null; }
            if (!channels.TryGetValue(player, out NetworkRoomClient expectedChannel) || expectedChannel != channel)
            { DiagnosticAck(session, ack, player, "Rejected:SynchronizationChannelMismatch"); return null; }
            if (!snapshot.CanAcknowledge(ack, session.ClientId, session.UserId, player.UserId, NetworkManager.Singleton.ServerTime.Time))
            { DiagnosticAck(session, ack, player, $"Rejected:{DiagnosticSnapshotFailure(snapshot, ack, session, player)} | ExpectedRequest={snapshot.RequestId} | ExpectedGeneration={snapshot.ConnectionGeneration} | ExpectedRevision={snapshot.SynchronizationRevision} | ExpectedObject={snapshot.CharacterObjectId} | ExpectedFingerprint={snapshot.StateFingerprint} | ActualFingerprint={ack.StateFingerprint} | ExpectedMode={snapshot.Mode} | ActualMode={ack.Mode}"); return null; }
            var latest = Capture(room, player, snapshot);
            if (latest.SemanticKey() != snapshot.SemanticKey()) { DiagnosticAck(session, ack, player, "NewerRevisionPublished"); return PublishRevision(player, latest); }
            try
            {
                if (!CompleteValidatedSynchronization(room.RoomId, room.MatchSessionId, session.ClientId, ack.ConnectionGeneration)) { DiagnosticAck(session, ack, player, "Rejected:CompletionPreconditionFailed"); return null; }
                snapshot.Stage = ReconnectStage.Completed; snapshot.RequiresSynchronization = false;
                completed[player] = snapshot; completionChannels[player] = channel;
                Debug.Log($"[RESTORE] OwnershipRestored | Request={snapshot.RequestId} | Generation={snapshot.ConnectionGeneration}");
                DiagnosticAck(session, ack, player, "Accepted:Completed");
                synchronizations.Remove(player); channels.Remove(player);
                player.PlayerObject?.GetComponent<ServerPlayerMovement>()?.ReplayReconnectMovement();
                return snapshot;
            }
            catch (Exception exception)
            {
                Debug.LogError($"[RESTORE ACK] Completion failed: {exception.GetType().Name}");
                player.InterruptUnconfirmedCompletion(snapshot.ConnectionGeneration, snapshot.DisconnectedAt,
                    snapshot.ReconnectDeadline, NetworkManager.Singleton.ServerTime.Time);
                completed.Remove(player); completionChannels.Remove(player);
                if (player.PlayerObject != null && player.PlayerObject.IsSpawned) player.PlayerObject.RemoveOwnership();
                if (NetworkManager.Singleton.ConnectedClients.ContainsKey(session.ClientId)) NetworkManager.Singleton.DisconnectClient(session.ClientId);
                return null;
            }
        }

        private ReconnectResult PublishRevision(RoomPlayer player, ReconnectResult snapshot)
        {
            snapshot.SynchronizationRevision = TrollArena.Shared.Gift.GiftNetworkBridge.NextStateRevision();
            synchronizations[player] = snapshot;
            return snapshot;
        }

        internal bool CompleteValidatedSynchronization(string roomId, string matchSessionId, ulong clientId, uint generation)
        {
            if (!Rooms.ReconnectLifecycleEnabled) { DiagnosticCompletionBlocked(null, "LifecycleGateDisabled"); return false; }
            if (!Rooms.TryGetRoom(roomId, out GameRoom room)) { DiagnosticCompletionBlocked(null, "RoomMissing"); return false; }
            if (room.MatchSessionId != matchSessionId || (room.RoomState != RoomState.STARTING && room.RoomState != RoomState.IN_MATCH))
            { DiagnosticCompletionBlocked(null, "MatchIdentityOrStateMismatch"); return false; }
            if (!room.Players.TryGetValue(clientId, out RoomPlayer player)) { DiagnosticCompletionBlocked(null, "ClientMappingMissing"); return false; }
            if (!reservations.TryGetValue(player, out uint reserved) || reserved != generation) { DiagnosticCompletionBlocked(player, "ReservationGenerationMismatch"); return false; }
            if (player.ConnectionGeneration != generation || player.ConnectionState != PlayerConnectionState.Restoring) { DiagnosticCompletionBlocked(player, "ParticipantGenerationOrStateMismatch"); return false; }
            if (NetworkManager.Singleton.ServerTime.Time >= player.RestoreStartedAt + Rooms.RestoreTimeout) { DiagnosticCompletionBlocked(player, "RestoreTimeout"); return false; }
            if (!NetworkManager.Singleton.ConnectedClients.ContainsKey(clientId)) { DiagnosticCompletionBlocked(player, "TransportNotConnected"); return false; }
            if (player.PlayerObject == null || !player.PlayerObject.IsSpawned) { DiagnosticCompletionBlocked(player, "OriginalCharacterMissing"); return false; }
            ulong diagnosticPreviousOwner = player.PlayerObject.OwnerClientId;
            player.PlayerObject.ChangeOwnership(clientId);
            RoomManager.ReconnectDiagnostic("OWNERSHIP_RESTORED", player, $"PreviousOwner={diagnosticPreviousOwner} | NewOwner={clientId} | ExpectedOwner={clientId} | ActualOwner={player.PlayerObject.OwnerClientId}");
            if (!player.TryCompleteRestore(clientId, generation, NetworkManager.Singleton.ServerTime.Time))
            { DiagnosticCompletionBlocked(player, "ParticipantCompletionRejected"); player.PlayerObject.RemoveOwnership(); return false; }
            // Keep movement and pickup suspended until the authenticated final receipt.
            reservations.Remove(player);
            synchronizations.Remove(player); channels.Remove(player);
            return true;
        }
        private void DiagnosticCompletionBlocked(RoomPlayer player, string reason)
        {
            string key = $"Completion:{player?.ClientId}:{player?.ConnectionGeneration}";
            if (diagnosticAcknowledgements.TryGetValue(key, out string previous) && previous == reason) return;
            diagnosticAcknowledgements[key] = reason;
            RoomManager.ReconnectDiagnostic("SYNC_ACK", player, "Validation=Rejected:Completion:" + reason);
        }

        private void Interrupt(RoomPlayer player, uint generation)
        {
            if (player.ConnectionGeneration != generation) return;
            RoomManager.ReconnectDiagnostic("RESTORE_ABORTED", player, $"Stage=Prepared | ReservedGeneration={generation}");
            if (player.PlayerObject != null && player.PlayerObject.IsSpawned)
                player.PlayerObject.RemoveOwnership();
            player.TryInterruptRestore(player.ClientId, generation, NetworkManager.Singleton.ServerTime.Time);
            RoomObjectVisibility.HideUnauthorizedForClient(player.ClientId);
            RoomManager.ReconnectDiagnostic("RESTORE_ABORTED", player, "Stage=Prepared | Phase=CleanupCompleted");
            reservations.Remove(player);
            synchronizations.Remove(player); channels.Remove(player);
        }
        public void RecoverUnconfirmedCompletion(PlayerSession session)
        {
            if (session == null || !Rooms.TryResolveParticipant(session.ClientId, out _, out RoomPlayer player) ||
                player.ClientId != session.ClientId || !completed.TryGetValue(player, out ReconnectResult result) ||
                completionReceipts.Contains(player)) return;
            RoomManager.ReconnectDiagnostic("RESTORE_ABORTED", player, $"Stage=CompletedUnconfirmed | Request={result.RequestId} | Revision={result.SynchronizationRevision}");
            player.InterruptUnconfirmedCompletion(result.ConnectionGeneration, result.DisconnectedAt,
                result.ReconnectDeadline, NetworkManager.Singleton.ServerTime.Time);
            if (player.PlayerObject != null && player.PlayerObject.IsSpawned) player.PlayerObject.RemoveOwnership();
            RoomObjectVisibility.HideUnauthorizedForClient(session.ClientId);
            RoomManager.ReconnectDiagnostic("RESTORE_ABORTED", player, "Stage=CompletedUnconfirmed | Phase=CleanupCompleted");
            completed.Remove(player); completionChannels.Remove(player);
        }

        private void Update()
        {
            if (Rooms == null || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;
            foreach (var entry in new List<KeyValuePair<RoomPlayer, ReconnectResult>>(completed))
            {
                if (entry.Key.ConnectionGeneration != entry.Value.ConnectionGeneration)
                { completed.Remove(entry.Key); completionChannels.Remove(entry.Key); completionReceipts.Remove(entry.Key); continue; }
                if (!completionReceipts.Contains(entry.Key) && NetworkManager.Singleton.ServerTime.Time >= entry.Value.RestoreDeadline)
                {
                    RoomManager.ReconnectDiagnostic("RESTORE_TIMEOUT", entry.Key, $"Stage=CompletedAwaitingFinalReceipt | Request={entry.Value.RequestId} | Revision={entry.Value.SynchronizationRevision}");
                    var sessions = FindFirstObjectByType<PlayerSessionManager>();
                    if (sessions != null && sessions.TryGetSession(entry.Key.ClientId, out PlayerSession session)) RecoverUnconfirmedCompletion(session);
                    if (NetworkManager.Singleton.ConnectedClients.ContainsKey(entry.Key.ClientId)) NetworkManager.Singleton.DisconnectClient(entry.Key.ClientId);
                }
            }
            foreach (var entry in new List<KeyValuePair<RoomPlayer, uint>>(reservations))
            {
                RoomPlayer player = entry.Key;
                if (player.ConnectionGeneration != entry.Value)
                { reservations.Remove(player); synchronizations.Remove(player); channels.Remove(player); continue; }
                if (!Rooms.TryResolveParticipant(player.ClientId, out GameRoom room, out _) ||
                    room.RoomState == RoomState.ENDED || player.ConnectionState != PlayerConnectionState.Restoring ||
                    NetworkManager.Singleton.ServerTime.Time >= player.RestoreStartedAt + Rooms.RestoreTimeout)
                {
                    RoomManager.ReconnectDiagnostic(NetworkManager.Singleton.ServerTime.Time >= player.RestoreStartedAt + Rooms.RestoreTimeout ? "RESTORE_TIMEOUT" : "RESTORE_ABORTED", player, "Stage=PreparedAwaitingAck");
                    Interrupt(player, entry.Value);
                    if (NetworkManager.Singleton.ConnectedClients.ContainsKey(player.ClientId))
                        NetworkManager.Singleton.DisconnectClient(player.ClientId);
                }
                else if (synchronizations.TryGetValue(player, out ReconnectResult snapshot))
                {
                    var current = Capture(room, player, snapshot);
                    if (current.SemanticKey() != snapshot.SemanticKey() && channels.TryGetValue(player, out NetworkRoomClient channel) && channel != null && channel.IsSpawned)
                        channel.ReconnectResultRpc(JsonUtility.ToJson(PublishRevision(player, current)), channel.RpcTarget.Single(player.ClientId, RpcTargetUse.Temp));
                }
            }
        }
        // Completion is reached only from the validated ACK path; ownership alone is never readiness.
    }
}
