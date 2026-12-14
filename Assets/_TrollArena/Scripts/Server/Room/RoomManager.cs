using System;
using System.Collections.Generic;
using TrollArena.Shared.Network;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Room
{
    public class RoomManager : MonoBehaviour
    {
        public static RoomManager Instance { get; private set; }
        // Controlled Step 09 runtime validation only; restore false after testing.
        public bool ReconnectLifecycleEnabled => true;
        public static void ReconnectDiagnostic(string eventName, RoomPlayer player = null, string detail = "")
        {
            try
            {
                GameRoom room = null;
                if (player != null) Instance?.TryResolveParticipant(player.ClientId, out room, out _);
                var character = player?.PlayerObject;
                var movement = character != null ? character.GetComponent<TrollArena.Shared.Player.NetworkPlayerMovement>() : null;
                Debug.Log($"[RECONNECT-DIAG][{eventName}] Utc={DateTime.UtcNow:O} | RoomId={room?.RoomId} | MatchSessionId={room?.MatchSessionId} | RoomState={room?.RoomState} | UserId={player?.UserId} | ClientId={player?.ClientId} | GameplayClientId={player?.GameplayClientId} | Generation={player?.ConnectionGeneration} | ParticipantState={player?.ConnectionState} | ParticipantReference={player?.GetHashCode()} | CharacterObjectId={character?.NetworkObjectId} | OwnerClientId={character?.OwnerClientId} | IsSpawned={character?.IsSpawned} | Position={(character != null ? character.transform.position.ToString("F3") : "unavailable")} | Deadline={player?.ReconnectDeadline} | RestoreStartedAt={player?.RestoreStartedAt} | RestoreTimeout={Instance?.RestoreTimeout} | ConnectionInputSuspended={movement?.ConnectionInputSuspended} | {detail}");
            }
            catch (Exception) { /* Diagnostics must never interrupt restoration. */ }
        }
        private const int DefaultMaxPlayers = 4;

        private readonly Dictionary<string, GameRoom> rooms = new();

        
        private readonly Dictionary<ulong, string> clientRooms = new();
        [SerializeField] private double countdownDuration = 5;
        [SerializeField] private double matchDuration = 10;
        [Header("Reconnect Settings")]
        [SerializeField, Min(1f)]
        private float reconnectGraceDuration = 60f;
        [SerializeField, Min(1f)] private float restoreTimeout = 15f;

        public double ReconnectGraceDuration => reconnectGraceDuration;
        public double CountdownDuration => countdownDuration;
        public double RestoreTimeout => restoreTimeout;

        public event Action<GameRoom> RoomStateChanged;
        public event Action<GameRoom> RoomRemoved;
        public event Action<GameRoom, RoomPlayer> PlayerTemporarilyDisconnected;
        public event Action<GameRoom, RoomPlayer> PlayerReconnectExpired;
        //private readonly Dictionary<string, HashSet<ulong>> returnToLobbyVotes = new();
        private string assignedRoomId;
        private void Awake()
        {
            Instance = this;
            ReconnectDiagnostic("SERVER_BUILD", detail: $"Protocol=1.3.0 | MVID={typeof(RoomManager).Assembly.ManifestModule.ModuleVersionId} | Executable={Environment.GetCommandLineArgs()[0]} | Assembly={typeof(RoomManager).Assembly.Location} | LifecycleGate={ReconnectLifecycleEnabled} | RestoreImplementation={typeof(PlayerRestoreCoordinator).FullName} | BackendOverridePresent={!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TROLLARENA_BACKEND_URL"))} | ManagerOverridePresent={!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TROLLARENA_MANAGER_URL"))}");
            Debug.Log("[ROOM] RoomManager initialized.");
        }
        private void OnDestroy() { if (Instance == this) Instance = null; }

        public bool TryGetRoom(string roomId, out GameRoom room)
        {
            room = null;
            return !string.IsNullOrWhiteSpace(roomId) && rooms.TryGetValue(roomId.Trim().ToUpperInvariant(), out room);
        }

        public bool TryResolveParticipant(ulong historicalClientId, out GameRoom room, out RoomPlayer player)
        {
            foreach (GameRoom candidate in rooms.Values)
                foreach (RoomPlayer participant in candidate.MatchParticipants.Values)
                    if (participant.HasTransportIdentity(historicalClientId))
                    { room = candidate; player = participant; return true; }
            room = null; player = null; return false;
        }

        public RoomPlayer ResolveCharacter(NetworkObject character)
        {
            if (character == null) return null;
            foreach (GameRoom room in rooms.Values)
                foreach (RoomPlayer participant in room.MatchParticipants.Values)
                    if (participant.PlayerObject == character) return participant;
            return null;
        }

        public bool IsCreator(NetworkObject target, RoomPlayer creator, ulong originalClientId)
        {
            RoomPlayer participant = ResolveCharacter(target);
            if (creator == null) TryResolveParticipant(originalClientId, out _, out creator);
            if (participant != null)
                return creator != null ? participant == creator : participant.HasTransportIdentity(originalClientId);
            return target != null && target.OwnerClientId == originalClientId;
        }

        internal bool CanRemap(GameRoom room, RoomPlayer player, ulong destination)
        {
            return (!clientRooms.TryGetValue(destination, out string mapped) || mapped == room.RoomId) &&
                (!room.players.TryGetValue(destination, out RoomPlayer occupant) || occupant == player);
        }

        internal void RemapParticipant(GameRoom room, RoomPlayer player, ulong from, ulong to)
        {
            room.players.Remove(from);
            clientRooms.Remove(from);
            room.players[to] = player;
            clientRooms[to] = room.RoomId;
            room.RemapHost(from, to);
        }
        public void SetAssignedRoomId(string roomId)
        {
            assignedRoomId = roomId?.Trim().ToUpperInvariant();
        }
        public bool ValidateConnectionIntent(ConnectionPayload payload, out string error)
        {
            error = null;

            if (payload == null || string.IsNullOrWhiteSpace(payload.userId))
            {
                error = "AuthenticationRequired";
                return false;
            }

            if (string.IsNullOrWhiteSpace(payload.roomId))
            {
                error = "InvalidRoomId";
                return false;
            }

            string roomId = payload.roomId.Trim().ToUpperInvariant();

            if (!string.IsNullOrWhiteSpace(assignedRoomId) && assignedRoomId != roomId)
            {
                error = "RoomMismatch";
                return false;
            }

            if (!rooms.TryGetValue(roomId, out GameRoom room))
            {
                if (rooms.Count == 0 && assignedRoomId == roomId && !payload.automaticReconnect && string.IsNullOrEmpty(payload.matchSessionId))
                    return true;

                error = "RoomNotFound";
                return false;
            }

            if (room.RoomState == RoomState.LOBBY)
            {
                if (payload.automaticReconnect)
                {
                    error = "MatchUnavailable";
                    return false;
                }

                if (room.IsFull)
                {
                    error = "RoomFull";
                    return false;
                }

                return true;
            }

            if (room.RoomState != RoomState.IN_MATCH && room.RoomState != RoomState.STARTING)
            {
                error = "MatchUnavailable";
                return false;
            }

            if (!room.TryGetOriginalPlayer(payload.userId, out RoomPlayer participant))
            {
                error = "NotMatchParticipant";
                return false;
            }

            if (participant.ConnectionState == PlayerConnectionState.PermanentlyRemoved)
            {
                error = "PermanentlyRemoved";
                return false;
            }

            NetworkManager networkManager = NetworkManager.Singleton;

            if (networkManager == null || !networkManager.IsServer)
            {
                error = "ServerUnavailable";
                return false;
            }

            if (networkManager.ConnectedClients.ContainsKey(participant.ClientId))
            {
                error = "DuplicateConnection";
                return false;
            }

            if (payload.automaticReconnect)
            {
                if (payload.matchSessionId != room.MatchSessionId)
                {
                    error = "MatchSessionMismatch";
                    return false;
                }

                if (!participant.CanReconnect(networkManager.ServerTime.Time))
                {
                    error = "ReconnectUnavailable";
                    return false;
                }
            }
            else
            {
                if (!string.IsNullOrEmpty(payload.matchSessionId) && payload.matchSessionId != room.MatchSessionId)
                {
                    error = "MatchSessionMismatch";
                    return false;
                }

                if (!participant.CanRejoin())
                {
                    error = "RejoinUnavailable";
                    return false;
                }
            }

            return true;
        }
        public bool TryCreateRoom(
            ulong clientId,
            string playerId,
            string avatarId,
            GameMode gameMode,
            out GameRoom room,
            out string error,
            string userId = "")
        {
            room = null;
            error = null;
            if (clientRooms.ContainsKey(clientId))
            {
                error = "Client is already in a room.";
                return false;
            }
            if (rooms.Count > 0)
            {
                error = "This game server already has an active room.";

                Debug.LogWarning(
                    "[ROOM] Cannot create room: Server already has a room."
                );

                return false;
            }
            string roomId = !string.IsNullOrWhiteSpace(assignedRoomId) ? assignedRoomId : GenerateRoomId();
            room = new GameRoom(roomId, clientId, DefaultMaxPlayers, gameMode);
            RoomPlayer host = new RoomPlayer(clientId, playerId, avatarId, userId);
            if (!room.TryAddPlayer(host))
            {
                error = "Create room failed.";
                room = null;
                return false;
            }
            rooms.Add(roomId, room);
            clientRooms.Add(clientId, roomId);

            return true;
        }

        public bool TryJoinRoom(
            ulong clientId,
            string playerId,
            string avatarId,
            string roomId,
            out GameRoom room,
            out string error,
            string userId = "")
        {
            room = null;
            error = null;
            if (clientRooms.ContainsKey(clientId))
            {
                error = "Client is already in a room.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(roomId))
            {
                error = "Room ID is empty.";
                return false;
            }
            roomId = roomId.Trim().ToUpperInvariant();
            if (!rooms.TryGetValue(roomId, out room))
            {
                error = "Room not found.";
                return false;
            }
            if (room.RoomState == RoomState.IN_MATCH || room.RoomState == RoomState.STARTING)
            {
                error = "UseAuthenticatedRestorePipeline";
                return false;
            }
            if (room.RoomState != RoomState.LOBBY)
            {
                error = "Room is not in lobby state.";
                return false;
            }
            if (room.IsFull)
            {
                error = "Room is full.";
                return false;
            }
            RoomPlayer player = new RoomPlayer(clientId, playerId, avatarId, userId);
            if (!room.TryAddPlayer(player))
            {
                error = "Join room failed.";
                return false;
            }
            clientRooms.Add(clientId, roomId);
            Debug.Log(
                $"[ROOM] Player joined room. " +
                $"RoomId={roomId}, " +
                $"ClientId={clientId}"
            );
            return true;
        }
        public bool TryHandleTemporaryDisconnect(
    ulong clientId,
    string userId,
    out GameRoom room)
        {
            room = null;

            NetworkManager networkManager =
                NetworkManager.Singleton;

            if (networkManager == null ||
                !networkManager.IsServer)
            {
                return false;
            }

            if (!TryGetRoomByClientId(clientId, out room))
                return false;

            if (room == null)
                return false;

            if (room.RoomState != RoomState.IN_MATCH &&
                room.RoomState != RoomState.STARTING)
            {
                return false;
            }

            if (!room.TryGetOriginalPlayer(
                    userId,
                    out RoomPlayer participant))
            {
                return false;
            }

            if (participant.ClientId != clientId)
                return false;

            if (!room.Players.TryGetValue(
                    clientId,
                    out RoomPlayer roomPlayer) ||
                roomPlayer != participant)
            {
                return false;
            }

            double serverTime =
                networkManager.ServerTime.Time;

            bool marked = participant.ConnectionState == PlayerConnectionState.AwaitingReconnect ||
                participant.ConnectionState == PlayerConnectionState.ReconnectExpired ||
                (participant.ConnectionState == PlayerConnectionState.Restoring ?
                participant.TryInterruptRestore(clientId, participant.ConnectionGeneration, serverTime) :
                participant.TryMarkDisconnected(serverTime, reconnectGraceDuration));
            if (!marked)
            {
                return false;
            }

            FindFirstObjectByType<TrollArena.Server.Gift.GiftDepositSystem>()?.CancelDeposit(participant.GameplayClientId);
            if (participant.PlayerObject != null && participant.PlayerObject.IsSpawned)
            {
                participant.PlayerObject.GetComponent<TrollArena.Shared.Player.NetworkPlayerPickupController>()?.ServerCancelUncommittedPickup();
                participant.PlayerObject.GetComponent<TrollArena.Shared.Player.NetworkPlayerMovement>()?.ServerSuspendConnectionInput();
                participant.PlayerObject.GetComponent<ServerPlayerMovement>()?.ServerResetInputSequence();
                participant.PlayerObject.RemoveOwnership();
            }

            Debug.Log(
                $"[TEMPORARY DISCONNECT] " +
                $"Room={room.RoomId} | " +
                $"UserId={participant.UserId} | " +
                $"ClientId={clientId} | " +
                $"State={participant.ConnectionState} | " +
                $"DisconnectedAt={participant.DisconnectedAt:F2} | " +
                $"Deadline={participant.ReconnectDeadline:F2}"
            );

            PlayerTemporarilyDisconnected?.Invoke(
                room,
                participant
            );

            int diagnosticCharacterCount = 0;
            foreach (var member in room.MatchParticipants.Values)
                if (member.PlayerObject != null && member.PlayerObject.IsSpawned) diagnosticCharacterCount++;
            int diagnosticGlobalCharacterCount = 0;
            foreach (var obj in networkManager.SpawnManager.SpawnedObjectsList)
                if (obj != null && obj.IsSpawned && obj.GetComponent<TrollArena.Shared.Player.NetworkPlayerState>() != null) diagnosticGlobalCharacterCount++;
            ReconnectDiagnostic("CHARACTER_RETAINED", participant, $"RoomParticipantCharacterCount={diagnosticCharacterCount} | GlobalSpawnedGameplayCharacterCount={diagnosticGlobalCharacterCount} | ParticipantCharacterObjectId={participant.PlayerObject?.NetworkObjectId}");

            return true;
        }
        public bool TryLeaveRoom(
            ulong clientId,
            out string roomId,
            out GameRoom room)
        {
            if (!clientRooms.TryGetValue(clientId, out roomId))
            {
                room = null;
                return false;
            }
            if (!rooms.TryGetValue(roomId, out room))
            {
                clientRooms.Remove(clientId);
                return false;
            }
            bool wasHost = room.IsHost(clientId);
            bool acceptedPermanentLeave = room.Players.TryGetValue(clientId, out RoomPlayer leaving) &&
                leaving.ConnectionState == PlayerConnectionState.PermanentlyRemoved;
            room.RemovePlayer(clientId);
            clientRooms.Remove(clientId);
            //if (returnToLobbyVotes.TryGetValue(roomId, out var votes))
            //{
            //    votes.Remove(clientId);
            //}
            if (room.Players.Count == 0)
            {
                if (HasPendingResults(room)) return true;
                if (room.RoomState == RoomState.ENDED && !room.ResultSubmissionFinished) return true;
                //returnToLobbyVotes.Remove(roomId);
                if ((room.RoomState == RoomState.STARTING || room.RoomState == RoomState.IN_MATCH) &&
                    (ReconnectLifecycleEnabled || acceptedPermanentLeave))
                    return true;
                rooms.Remove(roomId);
                RoomRemoved?.Invoke(room);
                Debug.Log($"[ROOM WORLD] Released Room={roomId}");
                room = null;
                return true;
            }
            if (wasHost && room.TryAssignNewHost())
            {
                Debug.Log(
                    $"[ROOM] Host migrated. " +
                    $"RoomId={roomId}, " +
                    $"NewHostClientId={room.HostClientId}"
                );
            }
            TryCompleteReturnToLobby(room);
            RoomStateChanged?.Invoke(room);
            return true;
        }

        public bool TryGetPlayerRoom(ulong clientId, out GameRoom room)
        {
            room = null;
            if (clientRooms.TryGetValue(clientId, out string roomId))
            {
                return rooms.TryGetValue(roomId, out room);
            }
            return false;
        }

        public bool TrySetPlayerReady(
            ulong clientId,
            bool isReady,
            out GameRoom room)
        {
            room = null;
            if (!clientRooms.TryGetValue(clientId, out string roomId))
            {
                return false;
            }
            if (!rooms.TryGetValue(roomId, out room))
            {
                return false;
            }
            return room.TrySetPlayerReady(clientId, isReady);
        }

        private string GenerateRoomId()
        {
            string roomId;
            do
            {
                roomId = Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant();
            } while (rooms.ContainsKey(roomId));
            return roomId;
        }

        public bool TryStartGame(
            ulong clientId,
            out GameRoom room)
        {
            if (!clientRooms.TryGetValue(clientId, out string roomId))
            {
                Debug.Log(
                    $"Client does not exist"
                    );
                room = null;
                return false;
            }
            if (!rooms.TryGetValue(roomId, out room))
            {
                Debug.Log(
                    $"Room does not exist"
                    );
                return false;
            }
            double currentServerTime = NetworkManager.Singleton.ServerTime.Time;
            bool start = room.TryStart(clientId, currentServerTime, countdownDuration);
            if (start)
            {
                //returnToLobbyVotes.Remove(room.RoomId);
                return true;
            }
            return false;
        }

        public bool TryChangeGameMode(
            ulong clientId,
            GameMode gameMode,
            out GameRoom room)
        {
            if (!clientRooms.TryGetValue(clientId, out string roomId))
            {
                room = null;
                return false;
            }
            if (!rooms.TryGetValue(roomId, out room))
            {
                return false;
            }
            return room.TryChangeMode(clientId, gameMode);
        }

        public bool TryChangeMap(
            ulong clientId,
            MapId mapId,
            out GameRoom room)
        {
            room = null;

            if (!TryGetRoomByClientId(clientId, out room))
                return false;
            if (!room.TryChangeMap(clientId, mapId))
                return false;

            RoomStateChanged?.Invoke(room);

            Debug.Log(
                $"[ROOM MAP] Changed | " +
                $"Room={room.RoomId} | " +
                $"Host={clientId} | " +
                $"Map={room.SelectedMapId}"
            );

            return true;
        }

        private void Update()
        {
            if (NetworkManager.Singleton == null)
                return;

            if (!NetworkManager.Singleton.IsServer)
                return;
            double serverTime = NetworkManager.Singleton.ServerTime.Time;
            foreach (GameRoom room in new List<GameRoom>(rooms.Values))
            {
                if (room.RoomState == RoomState.STARTING && serverTime >= room.MatchStartTime)
                {
                    bool tryEnterMatch = room.TryEnterMatch(matchDuration);
                    if (tryEnterMatch)
                    {
                        RoomStateChanged?.Invoke(room);
                    }
                }
                if (room.RoomState == RoomState.IN_MATCH && serverTime >= room.MatchEndTime)
                {
                    bool tryEndMatch = room.TryEndMatch();
                    if (tryEndMatch)
                    {
                        RoomStateChanged?.Invoke(room);
                    }
                }
                if (rooms.TryGetValue(room.RoomId, out GameRoom currentRoom) && currentRoom == room)
                    UpdateReconnectDeadlines(room, serverTime);
                if (room.RoomState == RoomState.ENDED && room.ResultsCaptured)
                {
                    foreach (RoomPlayer player in new List<RoomPlayer>(room.Players.Values))
                        if (!NetworkManager.Singleton.ConnectedClients.ContainsKey(player.ClientId))
                        { room.players.Remove(player.ClientId); clientRooms.Remove(player.ClientId); }
                    if (room.Players.Count > 0 && !room.ContainsPlayer(room.HostClientId)) room.TryAssignNewHost();
                    if (room.Players.Count == 0 && room.ResultSubmissionFinished && !HasPendingResults(room))
                    { rooms.Remove(room.RoomId); RoomRemoved?.Invoke(room); }
                    else if (room.Players.Count > 0) TryCompleteReturnToLobby(room);
                }
                if (room.RoomState == RoomState.LOBBY && room.Players.Count == 0 && !HasPendingResults(room) && rooms.Remove(room.RoomId))
                    RoomRemoved?.Invoke(room);
            }
        }
        private bool HasPendingResults(GameRoom room)
        {
            var results = FindFirstObjectByType<TrollArena.Server.Result.MatchResultNetworkHandler>();
            return results != null && results.HasPendingResultsForRoom(room.RoomId);
        }

        private void UpdateReconnectDeadlines(GameRoom room, double serverTime)
        {
            if (room.RoomState != RoomState.STARTING && room.RoomState != RoomState.IN_MATCH)
                return;

            foreach (RoomPlayer participant in new List<RoomPlayer>(room.MatchParticipants.Values))
            {
                // A timeout interrupts restoration without granting a fresh grace period.
                if (participant.ConnectionState == PlayerConnectionState.Restoring &&
                    serverTime >= participant.RestoreStartedAt + restoreTimeout)
                {
                    participant.TryInterruptRestore(participant.ClientId,
                        participant.ConnectionGeneration, serverTime);
                }
                else
                {
                    participant.TryMarkReconnectExpired(serverTime);
                }
                if (participant.TryReportReconnectExpiration())
                {
                    Debug.Log($"[RECONNECT EXPIRED] Room={room.RoomId} | UserId={participant.UserId} | Generation={participant.ConnectionGeneration}");
                    PlayerReconnectExpired?.Invoke(room, participant);
                }
                if (room.RoomState != RoomState.STARTING && room.RoomState != RoomState.IN_MATCH)
                    break;
            }
        }

        public bool TryGetRoomByClientId(
            ulong clientId,
            out GameRoom room)
        {
            room = null;
            if(!clientRooms.TryGetValue(clientId, out string roomId))
            {
                return false;
            }
            if (roomId == null) return false;
            if(!rooms.TryGetValue(roomId, out room)) return false;
            if(room == null) return false;
            return true;
        }

        public bool TryReturnRoomToLobby(ulong clientId, out GameRoom room)
        {
            room = null;

            if (!TryGetRoomByClientId(clientId, out room)) return false;

            if (!room.ContainsPlayer(clientId)) return false;

            if (!room.TryReturnToLobby()) return false;

            RoomStateChanged?.Invoke(room);

            return true;
        }
        public bool TryRequestReturnToLobby(ulong clientId, out GameRoom room)
        {
            room = null;

            if (!TryGetRoomByClientId(clientId, out room))
                return false;

            if (room.RoomState != RoomState.ENDED)
                return false;
            if (!room.TryReturnPlayerToLobby(clientId))
                return false;
            //if (!room.ContainsPlayer(clientId))
            //    return false;
            //RoomStateChanged?.Invoke(room);
            if (room.HaveAllPlayersReturnedToLobby())
            {
                if (room.TryReturnToLobby())
                {
                    RoomStateChanged?.Invoke(room);
                    return true;
                }
            }
            //if (!returnToLobbyVotes.TryGetValue(room.RoomId, out var votes))
            //{
            //    votes = new HashSet<ulong>();
            //    returnToLobbyVotes.Add(room.RoomId, votes);
            //}
            //if (!votes.Add(clientId))
            //    return false;
            ////votes.Add(clientId);

            //TryCompleteReturnToLobby(room);
            RoomStateChanged?.Invoke(room);
            return true;
        }

        private void TryCompleteReturnToLobby(GameRoom room)
        {
            if (room == null) return;
            if (room.RoomState != RoomState.ENDED) return;
            if (!room.HaveAllPlayersReturnedToLobby()) return;
            if (!room.TryReturnToLobby()) return;
            //if (!returnToLobbyVotes.TryGetValue(room.RoomId, out var votes))
            //    return;

            //votes.RemoveWhere(clientId => !room.ContainsPlayer(clientId));

            //if (votes.Count < room.Players.Count)
            //    return;

            //if (!room.TryReturnToLobby())
            //    return;

            //returnToLobbyVotes.Remove(room.RoomId);

            RoomStateChanged?.Invoke(room);

            Debug.Log($"[ROOM] Returned to lobby. RoomId={room.RoomId}");
        }
    }
}
