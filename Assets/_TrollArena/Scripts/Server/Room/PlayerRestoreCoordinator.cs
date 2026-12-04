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
        public ReconnectResult Prepare(PlayerSession session, ReconnectRequest request, NetworkRoomClient channel)
        {
            var result = new ReconnectResult { FailureReason = ReconnectFailureReason.AuthenticationRequired };
            if (session == null || request == null || string.IsNullOrEmpty(session.UserId) ||
                channel == null || !channel.IsSpawned || channel.OwnerClientId != session.ClientId ||
                !NetworkManager.Singleton.ConnectedClients.ContainsKey(session.ClientId)) return result;
            result.RoomId = request.RoomId; result.MatchSessionId = request.MatchSessionId;
            result.RequestId = request.RequestId;
            result.Mode = request.Mode;
            if (Rooms == null || !Rooms.TryGetRoom(request.RoomId, out GameRoom room) ||
                room.MatchSessionId != request.MatchSessionId)
            { result.FailureReason = ReconnectFailureReason.MatchNotFound; return result; }
            if (room.RoomState != RoomState.STARTING && room.RoomState != RoomState.IN_MATCH)
            { result.FailureReason = ReconnectFailureReason.MatchEnded; return result; }
            if (!room.TryGetOriginalPlayer(session.UserId, out RoomPlayer player))
            { result.FailureReason = ReconnectFailureReason.InvalidParticipant; return result; }
            result.ReconnectDeadline = player.ReconnectDeadline;
            if (player.ConnectionState == PlayerConnectionState.PermanentlyRemoved)
            { result.FailureReason = ReconnectFailureReason.PermanentlyRemoved; return result; }
            if (reservations.ContainsKey(player) || player.ConnectionState == PlayerConnectionState.Restoring)
            { result.FailureReason = ReconnectFailureReason.RestoreInProgress; return result; }
            if (player.IsConnected || NetworkManager.Singleton.ConnectedClients.ContainsKey(player.ClientId))
            { result.FailureReason = ReconnectFailureReason.DuplicateConnection; return result; }
            double now = NetworkManager.Singleton.ServerTime.Time;
            if (!Enum.IsDefined(typeof(ReconnectMode), request.Mode) ||
                !(request.Mode == ReconnectMode.Manual ? player.CanRejoin() : player.CanReconnect(now)))
            { result.FailureReason = ReconnectFailureReason.DeadlineExpired; return result; }
            if (room.RoomState == RoomState.IN_MATCH && (player.PlayerObject == null || !player.PlayerObject.IsSpawned))
            { result.FailureReason = ReconnectFailureReason.MissingCharacter; return result; }
            var carry = FindFirstObjectByType<PlayerCarrySystem>();
            var scores = FindFirstObjectByType<GiftScoreSystem>();
            var matches = FindFirstObjectByType<ServerMatchManager>();
            ulong source = player.GameplayClientId;
            if (!Rooms.CanRemap(room, player, session.ClientId) || carry == null || scores == null || matches == null ||
                !carry.CanTransferCarryState(source, session.ClientId) || !scores.CanTransferPlayerScore(source, session.ClientId) ||
                (room.RoomState == RoomState.IN_MATCH && !matches.TryGetMatch(room.RoomId, out _)) ||
                (matches.TryGetMatch(room.RoomId, out MatchContext context) &&
                    (context.MatchSessionId != room.MatchSessionId || !context.CanRemap(source, session.ClientId))))
            { result.FailureReason = ReconnectFailureReason.StateCollision; return result; }
            // Kept closed by default until the coordinated client/server activation checklist is satisfied.
            if (!Rooms.ReconnectLifecycleEnabled)
            { result.FailureReason = ReconnectFailureReason.SynchronizationUnavailable; return result; }
            ulong oldTransport = player.ClientId;
            if (!player.TryBeginRestore(session.ClientId, now, request.Mode == ReconnectMode.Manual))
            { result.FailureReason = ReconnectFailureReason.RestoreInProgress; return result; }
            uint generation = player.ConnectionGeneration;
            reservations.Add(player, generation);
            completed.Remove(player); completionChannels.Remove(player);
            completionReceipts.Remove(player);
            bool carryMoved = false, scoreMoved = false, contextMoved = false, mappingMoved = false, committed = false;
            try
            {
                // Preflight and commit run on Unity's main thread without yielding or external callbacks.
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
                        if (other.PlayerObject != null && other.PlayerObject.IsSpawned &&
                            other.ConnectionState != PlayerConnectionState.PermanentlyRemoved &&
                            !other.PlayerObject.IsNetworkVisibleTo(session.ClientId))
                            other.PlayerObject.NetworkShow(session.ClientId);
                    // Ownership stays with the server until the Step 09 acknowledgement boundary.
                    // This also blocks ownership-required item/combat RPCs while synchronizing.
                    player.PlayerObject.GetComponent<NetworkPlayerMovement>()?.ServerSuspendConnectionInput();
                    player.PlayerObject.GetComponent<ServerPlayerMovement>()?.ServerResetInputSequence();
                    carry.RefreshCarryWeight(session.ClientId);
                }
                FindFirstObjectByType<ScoringGiftSpawnSystem>()?.ShowRoomToClient(room.RoomId, session.ClientId);
                FindFirstObjectByType<TrollArena.Server.Item.ServerItemSpawnSystem>()?.ShowRoomToClient(room.RoomId, session.ClientId);
                result.Accepted = true; result.RequiresSynchronization = true;
                result.ConnectionGeneration = generation; result.FailureReason = ReconnectFailureReason.None;
                result = Capture(room, player, result);
                result.SynchronizationRevision = TrollArena.Shared.Gift.GiftNetworkBridge.NextStateRevision();
                synchronizations[player] = result;
                channels[player] = channel;
                Debug.Log($"[RESTORE] Prepared | Request={result.RequestId} | Generation={generation} | Revision={result.SynchronizationRevision}");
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
                // Committed dictionaries keep their new source; retries never copy data back or duplicate it.
                Debug.LogError($"[RESTORE] Preparation interrupted: {exception.GetType().Name}");
                Interrupt(player, generation);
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
            result.SynchronizationRevision = TrollArena.Shared.Gift.GiftNetworkBridge.NextStateRevision();
            return result;
        }

        public ReconnectResult Acknowledge(PlayerSession session, ReconnectRequest ack, NetworkRoomClient channel)
        {
            if (session == null || ack == null || channel == null || channel.OwnerClientId != session.ClientId ||
                !Rooms.TryGetRoom(ack.RoomId, out GameRoom room) || room.MatchSessionId != ack.MatchSessionId ||
                (room.RoomState != RoomState.STARTING && room.RoomState != RoomState.IN_MATCH) ||
                !room.TryGetOriginalPlayer(session.UserId, out RoomPlayer player) || player.ClientId != session.ClientId ||
                !NetworkManager.Singleton.ConnectedClients.ContainsKey(session.ClientId)) return null;
            if (completed.TryGetValue(player, out ReconnectResult confirmation) && player.IsConnected &&
                player.ConnectionGeneration == confirmation.ConnectionGeneration &&
                completionChannels.TryGetValue(player, out NetworkRoomClient completionChannel) && completionChannel == channel &&
                player.PlayerObject != null && player.PlayerObject.IsSpawned &&
                player.PlayerObject.NetworkObjectId == confirmation.CharacterObjectId && player.PlayerObject.OwnerClientId == session.ClientId &&
                confirmation.MatchesIdentity(ack, session.ClientId, session.UserId, player.UserId))
            {
                if (!completionReceipts.Contains(player) && NetworkManager.Singleton.ServerTime.Time >= confirmation.RestoreDeadline)
                { RecoverUnconfirmedCompletion(session); NetworkManager.Singleton.DisconnectClient(session.ClientId); return null; }
                if (ack.FinalReceipt)
                {
                    if (completionReceipts.Add(player))
                        Debug.Log($"[RESTORE] ReceiptConfirmed | Request={confirmation.RequestId} | Generation={confirmation.ConnectionGeneration}");
                    confirmation.Stage = ReconnectStage.ReceiptConfirmed;
                    player.PlayerObject?.GetComponent<NetworkPlayerMovement>()?.ServerResumeConnectionInput();
                }
                return confirmation;
            }
            if (ack.FinalReceipt || !synchronizations.TryGetValue(player, out ReconnectResult snapshot) ||
                !channels.TryGetValue(player, out NetworkRoomClient expectedChannel) || expectedChannel != channel ||
                !snapshot.CanAcknowledge(ack, session.ClientId, session.UserId, player.UserId, NetworkManager.Singleton.ServerTime.Time)) return null;
            var latest = Capture(room, player, snapshot);
            if (latest.SemanticKey() != snapshot.SemanticKey()) return PublishRevision(player, latest);
            try
            {
                if (!CompleteValidatedSynchronization(room.RoomId, room.MatchSessionId, session.ClientId, ack.ConnectionGeneration)) return null;
                snapshot.Stage = ReconnectStage.Completed; snapshot.RequiresSynchronization = false;
                completed[player] = snapshot; completionChannels[player] = channel;
                Debug.Log($"[RESTORE] OwnershipRestored | Request={snapshot.RequestId} | Generation={snapshot.ConnectionGeneration}");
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
            if (!Rooms.ReconnectLifecycleEnabled || !Rooms.TryGetRoom(roomId, out GameRoom room) ||
                room.MatchSessionId != matchSessionId || (room.RoomState != RoomState.STARTING && room.RoomState != RoomState.IN_MATCH) ||
                !room.Players.TryGetValue(clientId, out RoomPlayer player) ||
                !reservations.TryGetValue(player, out uint reserved) || reserved != generation ||
                player.ConnectionGeneration != generation || player.ConnectionState != PlayerConnectionState.Restoring ||
                NetworkManager.Singleton.ServerTime.Time >= player.RestoreStartedAt + Rooms.RestoreTimeout ||
                !NetworkManager.Singleton.ConnectedClients.ContainsKey(clientId)) return false;
            if (player.PlayerObject == null || !player.PlayerObject.IsSpawned) return false;
            player.PlayerObject.ChangeOwnership(clientId);
            if (!player.TryCompleteRestore(clientId, generation, NetworkManager.Singleton.ServerTime.Time))
            { player.PlayerObject.RemoveOwnership(); return false; }
            // Keep movement and pickup suspended until the authenticated final receipt.
            reservations.Remove(player);
            synchronizations.Remove(player); channels.Remove(player);
            return true;
        }

        private void Interrupt(RoomPlayer player, uint generation)
        {
            if (player.ConnectionGeneration != generation) return;
            if (player.PlayerObject != null && player.PlayerObject.IsSpawned)
                player.PlayerObject.RemoveOwnership();
            player.TryInterruptRestore(player.ClientId, generation, NetworkManager.Singleton.ServerTime.Time);
            reservations.Remove(player);
            synchronizations.Remove(player); channels.Remove(player);
        }
        public void RecoverUnconfirmedCompletion(PlayerSession session)
        {
            if (session == null || !Rooms.TryResolveParticipant(session.ClientId, out _, out RoomPlayer player) ||
                player.ClientId != session.ClientId || !completed.TryGetValue(player, out ReconnectResult result) ||
                completionReceipts.Contains(player)) return;
            player.InterruptUnconfirmedCompletion(result.ConnectionGeneration, result.DisconnectedAt,
                result.ReconnectDeadline, NetworkManager.Singleton.ServerTime.Time);
            if (player.PlayerObject != null && player.PlayerObject.IsSpawned) player.PlayerObject.RemoveOwnership();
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
