using System.Collections.Generic;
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
    }
}

