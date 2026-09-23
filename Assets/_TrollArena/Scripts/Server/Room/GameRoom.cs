using System.Collections.Generic;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using UnityEngine;

namespace TrollArena.Server.Room
{
    public class GameRoom
    {
        public string RoomId { get; }
        public ulong HostClientId { get; private set; }
        public int MaxPlayers { get; }
        private RoomState roomState;
        public RoomState RoomState => roomState;
        private GameMode gameMode;
        public GameMode GameMode => gameMode;
        private double matchStartTime;
        public double MatchStartTime => matchStartTime;
        private double matchEndTime;
        public double MatchEndTime => matchEndTime;
        

        public IReadOnlyDictionary<ulong, RoomPlayer> Players => players;

        public readonly Dictionary<ulong, RoomPlayer> players = new();

        public GameRoom(string roomId, ulong hostClientId, int maxPlayers, GameMode gameMode)
        {
            RoomId = roomId;
            HostClientId = hostClientId;
            MaxPlayers = maxPlayers;
            roomState = RoomState.LOBBY;
            this.gameMode = gameMode;
        }

        public bool IsFull => players.Count >= MaxPlayers;

        public bool ContainsPlayer(ulong clientId)
        {
            return players.ContainsKey(clientId);
        }

        public bool TryAddPlayer(RoomPlayer player)
        {
            if (player.ClientId == HostClientId)
            {
                player.SetReady(true);
            }
            if (player == null || IsFull)
            {
                return false;
            }
            PlayerTeam team;
            if (gameMode == GameMode.FFA)
            { 
                team = PlayerTeam.NONE; 
            } else
            {
                team = GetAvailableTeam();
            }
            if (players.TryAdd(player.ClientId, player)) 
            {
                player.SetPlayerTeam(team);
                return true;
            }
            return false;
        }

        public bool RemovePlayer(ulong clientId)
        {
            return players.Remove(clientId);
        }

        public bool IsHost(ulong clientId)
        {
            return HostClientId == clientId;
        }

        public bool TryAssignNewHost()
        {
            foreach (RoomPlayer player in players.Values)
            {
                HostClientId = player.ClientId;
                player.SetReady(true);
                return true;
            }
            return false;
        }

        public bool TrySetPlayerReady(ulong clientId, bool isReady)
        {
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
                RoomPlayerSnapshot roomPlayerSnapshot = new(player.ClientId, player.PlayerId, player.IsReady, player.PlayerTeam);
                roomPlayerSnapshots.Add(roomPlayerSnapshot);
            }
            return new RoomStateSnapshot(RoomId, HostClientId, roomPlayerSnapshots.ToArray(), roomState, gameMode, matchStartTime, matchEndTime);
        }

        public void SetRoomState(RoomState state)
        {
            roomState = state;
        }

        public void SetGameMode(GameMode gameMode)
        {
            this.gameMode = gameMode;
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
            if (gameMode == GameMode.FFA && players.Count < 2)
            {
                Debug.Log(
                    $"Players are not enough to start FFA mode");
                return false;
            }
            if (gameMode == GameMode.TEAM_2V2 && players.Count != 4)
            {
                Debug.Log(
                    $"Players are not enough to start 2V2 mode");
                return false;
            }
            roomState = RoomState.STARTING;
            matchStartTime = countDownDuration + currentServerTime;
            return true;
        }

        public bool TryChangeMode(
            ulong clientId,
            GameMode gameMode) 
        {
            if (roomState != RoomState.LOBBY) return false;
            if (!players.ContainsKey(clientId)) return false;
            if (!IsHost(clientId)) return false;
            if (this.gameMode == gameMode) return false;
            this.gameMode = gameMode;
            PlayerTeam team = PlayerTeam.NONE;
            foreach (RoomPlayer player in players.Values) 
            {
                if (gameMode == GameMode.TEAM_2V2) team = GetAvailableTeam();
                bool isHost = IsHost(player.ClientId);
                player.SetReady(isHost); 
                player.SetPlayerTeam(team);
            }
            return true;
        }

        public bool TryEnterMatch(double matchDuration)
        {
            if (roomState != RoomState.STARTING) return false;
            roomState = RoomState.IN_MATCH;
            matchEndTime = matchStartTime + matchDuration;
            return true;
        }

        public bool TryEndMatch()
        {
            if(roomState != RoomState.IN_MATCH) return false;
            roomState = RoomState.ENDED;
            return true;
        }

        public PlayerTeam GetAvailableTeam()
        {
            int teamACount = 0;
            int teamBCount = 0;
            foreach(RoomPlayer player in players.Values)
            {
                if(player.PlayerTeam == PlayerTeam.TEAM_A) teamACount++;
                if(player.PlayerTeam == PlayerTeam.TEAM_B) teamBCount++;
            }
            if(teamACount <= teamBCount) return PlayerTeam.TEAM_A;
            return PlayerTeam.TEAM_B;
        }

        public void ReassignTeam()
        {
            foreach(RoomPlayer player in players.Values)
            {
                player.SetPlayerTeam(PlayerTeam.NONE);
            }
            foreach(RoomPlayer player in players.Values)
            {
                if (gameMode == GameMode.TEAM_2V2) 
                { 
                    PlayerTeam team = GetAvailableTeam();
                    player.SetPlayerTeam(team);
                }
                
            }
        }

        public void ResetReady()
        {
            foreach(RoomPlayer player in players.Values)
            {
                player.SetReady(false);
            }
        }
    }
}

