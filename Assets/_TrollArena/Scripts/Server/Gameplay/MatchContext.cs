using System.Collections.Generic;
using TrollArena.Server.Room;
using TrollArena.Shared.Player;
using Unity.Netcode;

namespace TrollArena.Server.Gameplay
{
    public sealed class MatchContext
    {
        public string RoomId { get; }
        public GameRoom Room { get; }

        public double StartTime { get; }

        public readonly HashSet<ulong> PlayerIds = new();
        public readonly Dictionary<ulong, string> PlayerIdsByClient = new();
        public readonly Dictionary<ulong, string> PlayerAvatars = new();
        public readonly Dictionary<ulong, PlayerTeam> PlayerTeams = new();
        public readonly HashSet<NetworkObject> SpawnedItems = new();
        public readonly HashSet<NetworkObject> SpawnedGifts = new();

        public MatchContext(GameRoom room)
        {
            Room = room;
            RoomId = room.RoomId;
            StartTime = room.MatchStartTime;

            //foreach (ulong clientId in room.Players.Keys)
            //{
            //    PlayerIds.Add(clientId);
            //}
            foreach (RoomPlayer player in room.Players.Values)
            {
                if (player == null) continue;

                PlayerIds.Add(player.ClientId);
                PlayerIdsByClient[player.ClientId] = player.PlayerId;
                PlayerAvatars[player.ClientId] = player.AvatarId;
                PlayerTeams[player.ClientId] = player.PlayerTeam;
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