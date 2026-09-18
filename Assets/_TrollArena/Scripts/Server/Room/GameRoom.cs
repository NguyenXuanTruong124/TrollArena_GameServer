using System.Collections.Generic;
using TrollArena.Shared.Room;
using Unity.VisualScripting;
using UnityEngine;

namespace TrollArena.Server.Room
{
    public class GameRoom
    {
        public string RoomId { get; }
        public ulong HostClientId { get; private set; }
        public int MaxPlayers { get; }

        public IReadOnlyDictionary<ulong, RoomPlayer> Players => players;

        public readonly Dictionary<ulong, RoomPlayer> players = new();

        public GameRoom(string roomId, ulong hostClientId, int maxPlayers)
        {
            RoomId = roomId;
            HostClientId = hostClientId;
            MaxPlayers = maxPlayers;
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
            return players.TryAdd(player.ClientId, player);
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
                RoomPlayerSnapshot roomPlayerSnapshot = new(player.ClientId, player.PlayerId, player.IsReady);
                roomPlayerSnapshots.Add(roomPlayerSnapshot);
            }
            return new RoomStateSnapshot(RoomId, HostClientId, roomPlayerSnapshots.ToArray());
        }
    }
}

