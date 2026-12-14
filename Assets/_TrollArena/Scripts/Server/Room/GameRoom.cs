using System.Collections.Generic;
using TrollArena.Server.GameModes;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Room
{
    public class GameRoom
    {
        public string RoomId { get; }
        public Vector3 WorldOffset { get; private set; } = Vector3.zero;
        public ulong HostClientId { get; private set; }
        public int MaxPlayers { get; }
        private RoomState roomState;
        public RoomState RoomState => roomState;
        private GameMode gameMode;
        public GameMode GameMode => gameMode;
        private IGameModeRule gameModeRule;
        private double matchStartTime;
        public double MatchStartTime => matchStartTime;
        private double matchEndTime;
        public double MatchEndTime => matchEndTime;
        public double MatchDuration { get; private set; }
        public string MatchSessionId { get; private set; }
        public bool ResultsCaptured { get; set; }
        public bool ResultSubmissionFinished { get; set; }
        public System.DateTime MatchStartUtc { get; private set; }
        public System.DateTime MatchEndUtc { get; private set; }
        public MapId SelectedMapId { get; private set; } = MapId.Winter;

        public IReadOnlyDictionary<ulong, RoomPlayer> Players => players;

        public readonly Dictionary<ulong, RoomPlayer> players = new();
        private readonly Dictionary<string, RoomPlayer> matchParticipantsByUserId = new();
        public IReadOnlyDictionary<string, RoomPlayer> MatchParticipants => matchParticipantsByUserId;
        public List<ulong> GetConnectedClientIds()
        {
            List<ulong> connectedClientIds = new();

            NetworkManager networkManager =
                NetworkManager.Singleton;

            if (networkManager == null ||
                !networkManager.IsServer)
            {
                return connectedClientIds;
            }

            foreach (RoomPlayer player in players.Values)
            {
                if (player == null)
                    continue;

                if (player.ConnectionState ==
                    PlayerConnectionState.PermanentlyRemoved)
                {
                    continue;
                }

                if (!networkManager.ConnectedClients
                        .ContainsKey(player.ClientId))
                {
                    continue;
                }

                connectedClientIds.Add(player.ClientId);
            }

            return connectedClientIds;
        }
        public int GetConnectedPlayerCount()
        {
            return GetConnectedClientIds().Count;
        }
        public bool IsOriginalPlayer(string userId)
        {
            if (string.IsNullOrEmpty(userId)) return false;
            return matchParticipantsByUserId.ContainsKey(userId);
        }

        public bool TryGetOriginalPlayer(string userId, out RoomPlayer player)
        {
            player = null;
            if (string.IsNullOrEmpty(userId)) return false;
            return matchParticipantsByUserId.TryGetValue(userId, out player);
        }

        //public bool TryRejoinPlayer(ulong newClientId, string playerId, string avatarId, string userId, out RoomPlayer rejoinedPlayer)
        //{
        //    rejoinedPlayer = null;
        //    if (!IsOriginalPlayer(userId)) return false;

        //    if (matchParticipantsByUserId.TryGetValue(userId, out RoomPlayer originalPlayer))
        //    {
        //        ulong oldClientId = originalPlayer.ClientId;
        //        if (oldClientId != newClientId)
        //        {
        //            players.Remove(oldClientId);
        //            originalPlayer.UpdateClientId(newClientId);
        //        }

        //        players[newClientId] = originalPlayer;
        //        rejoinedPlayer = originalPlayer;
        //        return true;
        //    }

        //    return false;
        //}
        public bool TryRejoinPlayer(ulong newClientId, string playerId, string avatarId, string userId, out RoomPlayer rejoinedPlayer)
        {
            rejoinedPlayer = null;

            if (roomState != RoomState.IN_MATCH &&
                roomState != RoomState.STARTING)
            {
                return false;
            }

            if (!TryGetOriginalPlayer(userId, out RoomPlayer originalPlayer))
            {
                return false;
            }

            if (originalPlayer.ConnectionState ==
                PlayerConnectionState.PermanentlyRemoved)
            {
                Debug.LogWarning(
                    $"[REJOIN] Participant permanently removed. UserId={userId}"
                );

                return false;
            }

            ulong oldClientId = originalPlayer.ClientId;

            NetworkManager networkManager = NetworkManager.Singleton;

            if (networkManager == null || !networkManager.IsServer) return false;
            if (oldClientId != newClientId &&
                networkManager.ConnectedClients.ContainsKey(oldClientId))
            {
                Debug.LogWarning(
                    $"[REJOIN] Duplicate connection rejected. " +
                    $"UserId={userId} | OldClientId={oldClientId} | " +
                    $"NewClientId={newClientId}"
                );

                return false;
            }
            if (players.TryGetValue(newClientId, out RoomPlayer existingPlayer) &&
                existingPlayer != originalPlayer)
            {
                return false;
            }

            if (roomState == RoomState.IN_MATCH)
            {
                NetworkObject playerObject = originalPlayer.PlayerObject;

                if (playerObject == null || !playerObject.IsSpawned)
                {
                    Debug.LogWarning(
                        $"[REJOIN] Original character not found. UserId={userId}"
                    );

                    return false;
                }
            }
            if (oldClientId != newClientId)
            {
                players.Remove(oldClientId);

                originalPlayer.UpdateClientId(newClientId);
            }

            players[newClientId] = originalPlayer;

            rejoinedPlayer = originalPlayer;

            Debug.Log(
                $"[REJOIN VALIDATED] Room={RoomId} | " +
                $"UserId={userId} | OldClientId={oldClientId} | " +
                $"NewClientId={newClientId}"
            );

            return true;
        }
        public GameRoom(string roomId, ulong hostClientId, int maxPlayers, GameMode gameMode)
        {
            RoomId = roomId;
            HostClientId = hostClientId;
            MaxPlayers = maxPlayers;
            roomState = RoomState.LOBBY;
            this.gameMode = gameMode;
            MatchSessionId = System.Guid.NewGuid().ToString();
            gameModeRule = GameModeFactory.CreateGameMode(gameMode);
        }

        public bool IsFull => players.Count >= MaxPlayers;

        public bool ContainsPlayer(ulong clientId)
        {
            return players.ContainsKey(clientId);
        }

        public bool TryAddPlayer(RoomPlayer player)
        {
            if (player == null || IsFull)
            {
                return false;
            }
            if (player.ClientId == HostClientId)
            {
                player.SetReady(true);
            }
            if (players.TryAdd(player.ClientId, player)) 
            {
                if (roomState == RoomState.LOBBY)
                {
                    gameModeRule.SetupPlayers(players.Values);
                }
                return true;
            }
            return false;
        }

        public bool RemovePlayer(ulong clientId)
        {
            if(!players.Remove(clientId)) return false;
            if (roomState == RoomState.LOBBY)
            {
                gameModeRule.SetupPlayers(players.Values);
            }
            return true;
        }

        public bool IsHost(ulong clientId)
        {
            return HostClientId == clientId;
        }
        internal void RemapHost(ulong from, ulong to) { if (HostClientId == from) HostClientId = to; }

        public bool TryAssignNewHost()
        {
            foreach (RoomPlayer player in players.Values)
            {
                HostClientId = player.ClientId;
                player.SetReady(roomState == RoomState.LOBBY && player.Phase == RoomPlayerPhase.IN_LOBBY);
                return true;
            }
            return false;
        }

        public bool TrySetPlayerReady(ulong clientId, bool isReady)
        {
            if (roomState != RoomState.LOBBY)
                return false;
            if (!players.TryGetValue(clientId, out RoomPlayer player)) 
            {
                return false;
            }
            player.SetReady(isReady);
            return true;
        }

        public bool AreAllPlayersReady()
        {
            if(players.Count == 0) return false;
            foreach(RoomPlayer player in players.Values)
            {
                if (!player.IsReady) return false;
            }
            return true;
        }

        public RoomStateSnapshot CreateRoomStateSnapshot()
        {
            List<RoomPlayerSnapshot> roomPlayerSnapshots = new List<RoomPlayerSnapshot>();
            foreach(RoomPlayer player in players.Values)
            {
                RoomPlayerSnapshot roomPlayerSnapshot = new(player.ClientId, player.PlayerId, player.IsReady, player.PlayerTeam, player.AvatarId, player.Phase);
                roomPlayerSnapshots.Add(roomPlayerSnapshot);
            }
            return new RoomStateSnapshot(RoomId, HostClientId, roomPlayerSnapshots.ToArray(), roomState, gameMode, matchStartTime, matchEndTime, SelectedMapId, MatchSessionId);
        }

        public bool TryStart(
            ulong clientId,
            double currentServerTime,
            double countDownDuration)
        {
            if (roomState != RoomState.LOBBY)
            {
                Debug.Log(
                    $"Room not at lobby state");
                return false;
            }
            if (!players.ContainsKey(clientId))
            {
                Debug.Log(
                    $"Player not in lobby");
                return false;
            }
            if (!IsHost(clientId)) 
            {
                Debug.Log(
                    $"Client is not host");
                return false; 
            }
            if (!AreAllPlayersReady())
            {
                Debug.Log(
                    $"All players are not ready");
                return false;
            }
            if(!gameModeRule.CanStart(players.Values)) return false;
            roomState = RoomState.STARTING;
            ResultsCaptured = ResultSubmissionFinished = false;
            MatchSessionId = System.Guid.NewGuid().ToString();
            matchStartTime = countDownDuration + currentServerTime;

            matchParticipantsByUserId.Clear();
            foreach (RoomPlayer player in players.Values)
            {
                if (!string.IsNullOrEmpty(player.UserId))
                {
                    player.ResetMatchConnectionState();
                    matchParticipantsByUserId[player.UserId] = player;
                }
            }
            return true;
        }

        public bool TryChangeMode(
            ulong clientId,
            GameMode gameMode) 
        {
            if (roomState != RoomState.LOBBY && roomState != RoomState.ENDED) return false;
            if (!players.TryGetValue(clientId, out RoomPlayer host))
                return false;
            //if (!players.ContainsKey(clientId)) return false;
            if (!IsHost(clientId)) return false;
            if (host.Phase != RoomPlayerPhase.IN_LOBBY)
                return false;
            if (this.gameMode == gameMode) return false;
            IGameModeRule newRule = GameModeFactory.CreateGameMode(gameMode);
            if (newRule == null) return false;
            gameModeRule = newRule;
            this.gameMode = gameMode;
            gameModeRule.SetupPlayers(players.Values);
            foreach (RoomPlayer player in players.Values) 
            {
                bool isHost = IsHost(player.ClientId);
                player.SetReady(isHost); 
            }
            return true;
        }

        public bool TryChangeMap(ulong clientId, MapId newMapId)
        {
            if (roomState != RoomState.LOBBY)
                return false;

            if (!players.TryGetValue(clientId, out RoomPlayer player))
                return false;

            if (!IsHost(clientId))
                return false;

            if (player.Phase != RoomPlayerPhase.IN_LOBBY)
                return false;

            if (newMapId != MapId.Winter &&
                newMapId != MapId.Arena)
                return false;

            if (SelectedMapId == newMapId)
                return false;

            SelectedMapId = newMapId;

            Debug.Log(
                $"[ROOM MAP] Room={RoomId} | " +
                $"Host={clientId} | Map={SelectedMapId}"
            );

            return true;
        }


        public bool TryEnterMatch(double matchDuration)
        {
            if (roomState != RoomState.STARTING) return false;
            roomState = RoomState.IN_MATCH;
            MatchDuration = matchDuration;
            matchEndTime = matchStartTime + matchDuration;
            MatchStartUtc = System.DateTime.UtcNow;
            return true;
        }

        public bool TryEndMatch()
        {
            if(roomState != RoomState.IN_MATCH) return false;
            roomState = RoomState.ENDED;
            MatchEndUtc = System.DateTime.UtcNow;
            foreach (RoomPlayer participant in matchParticipantsByUserId.Values)
                participant.EndMatchConnectionState();
            foreach (RoomPlayer player in players.Values)
            {
                player.ViewResult();
                player.SetReady(IsHost(player.ClientId));
            }
            return true;
        }
        public void ResetReady()
        {
            foreach(RoomPlayer player in players.Values)
            {
                player.SetReady(false);
            }
        }

        public bool TryReturnToLobby()
        {
            Debug.Log(
    $"[LOBBY CHECK] Room={RoomId} | " +
    $"State={roomState} | " +
    $"Players={players.Count} | " +
    $"Participants={matchParticipantsByUserId.Count}"
);
            if (roomState != RoomState.ENDED) return false;
            if (!HaveAllPlayersReturnedToLobby()) return false;
            roomState = RoomState.LOBBY;

            matchStartTime = 0;
            gameModeRule.SetupPlayers(players.Values);
            matchEndTime = 0;
            MatchDuration = 0;
            MatchStartUtc = default;
            MatchEndUtc = default;
            matchParticipantsByUserId.Clear();

            foreach (RoomPlayer player in players.Values)
            {
                player.SetReady(IsHost(player.ClientId));
                player.ResetMatchConnectionState();
                Debug.Log(
        $"[LOBBY PLAYER] " +
        $"ClientId={player.ClientId} | " +
        $"UserId={player.UserId} | " +
        $"Phase={player.Phase} | " +
        $"ConnectionState={player.ConnectionState}"
    );
            }
            Debug.Log(
    $"[LOBBY RESET SUCCESS] " +
    $"Room={RoomId} | " +
    $"State={roomState} | " +
    $"Players={players.Count} | " +
    $"Participants={matchParticipantsByUserId.Count}"
);
            return true;
        }
        public bool TryReturnPlayerToLobby(ulong clientId)
        {
            if (roomState != RoomState.ENDED)
                return false;

            if (!players.TryGetValue(clientId, out RoomPlayer player))
                return false;

            if (player.Phase == RoomPlayerPhase.IN_LOBBY)
                return false;

            player.ReturnToLobby();

            Debug.Log(
                $"[PLAY AGAIN] Player returned to lobby | " +
                $"Room={RoomId} | Client={clientId}"
            );
            player.SetReady(IsHost(clientId));
            return true;
        }
        public bool HaveAllPlayersReturnedToLobby()
        {
            if (players.Count == 0)
                return false;

            foreach (RoomPlayer player in players.Values)
            {
                if (player.Phase != RoomPlayerPhase.IN_LOBBY)
                    return false;
            }

            return true;
        }
    }
}

