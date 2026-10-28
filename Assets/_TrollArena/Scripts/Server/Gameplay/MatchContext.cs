using System.Collections.Generic;
using TrollArena.Server.Room;
using Unity.Netcode;

namespace TrollArena.Server.Gameplay
{
    public sealed class MatchContext
    {
        public string RoomId { get; }
        public GameRoom Room { get; }

        public double StartTime { get; }

        public readonly HashSet<ulong> PlayerIds = new();

        public readonly HashSet<NetworkObject> SpawnedItems = new();
        public readonly HashSet<NetworkObject> SpawnedGifts = new();

        public MatchContext(GameRoom room)
        {
            Room = room;
            RoomId = room.RoomId;
            StartTime = room.MatchStartTime;

            foreach (ulong clientId in room.Players.Keys)
            {
                PlayerIds.Add(clientId);
            }
        }

        public bool ContainsPlayer(ulong clientId)
        {
            return PlayerIds.Contains(clientId);
        }

        public void RegisterItem(NetworkObject item)
        {
            if (item != null)
                SpawnedItems.Add(item);
        }

        public void RegisterGift(NetworkObject gift)
        {
            if (gift != null)
                SpawnedGifts.Add(gift);
        }
    }
}