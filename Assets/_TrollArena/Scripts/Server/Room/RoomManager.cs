using System;
using System.Collections.Generic;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Room
{
    public class RoomManager : MonoBehaviour
    {
        private const int DefaultMaxPlayers = 4;

        private readonly Dictionary<string, GameRoom> rooms = new();

        
        private readonly Dictionary<ulong, string> clientRooms = new();
        [SerializeField] private double countdownDuration = 5;
        [SerializeField] private double matchDuration = 10;
        public double CountdownDuration => countdownDuration;

        public event Action<GameRoom> RoomStateChanged;
        public event Action<GameRoom> RoomRemoved;
        //private readonly Dictionary<string, HashSet<ulong>> returnToLobbyVotes = new();
        private string assignedRoomId;
        private void Awake()
        {
            Debug.Log("[ROOM] RoomManager initialized.");
        }
        public void SetAssignedRoomId(string roomId)
        {
            assignedRoomId = roomId?.Trim().ToUpperInvariant();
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
            //string roomId = GenerateRoomId();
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

            Debug.Log(
    $"[ROOM] Room created. " +
    $"RoomId={roomId}, " +
    $"HostClientId={clientId}"
);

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
                if (!room.IsOriginalPlayer(userId))
                {
                    error = "The match has already started! Please wait until it ends.";
                    return false;
                }

                if (!room.TryRejoinPlayer(clientId, playerId, avatarId, userId, out RoomPlayer rejoinedPlayer))
                {
                    error = "Failed to rejoin room.";
                    return false;
                }

                clientRooms[clientId] = roomId;
                Debug.Log(
                    $"[ROOM] Original player rejoined room during match. " +
                    $"RoomId={roomId}, " +
                    $"ClientId={clientId}, " +
                    $"UserId={userId}"
                );
                return true;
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
            room.RemovePlayer(clientId);
            clientRooms.Remove(clientId);
            //if (returnToLobbyVotes.TryGetValue(roomId, out var votes))
            //{
            //    votes.Remove(clientId);
            //}
            if (room.Players.Count == 0)
            {
                //returnToLobbyVotes.Remove(roomId);
                RoomRemoved?.Invoke(room);
                rooms.Remove(roomId);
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
            foreach (GameRoom room in rooms.Values)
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
