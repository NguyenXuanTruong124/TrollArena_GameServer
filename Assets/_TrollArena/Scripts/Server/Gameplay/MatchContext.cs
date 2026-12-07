using System.Collections.Generic;
using TrollArena.Server.Room;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Netcode;

namespace TrollArena.Server.Gameplay
{
    public sealed class MatchContext
    {
        public string RoomId { get; }
        public GameRoom Room { get; }
        public string MatchSessionId { get; }

        public double StartTime { get; }
        public MapId SelectedMapId { get; }
        public readonly HashSet<ulong> PlayerIds = new();
        public readonly Dictionary<ulong, string> PlayerIdsByClient = new();
        public readonly Dictionary<ulong, string> UserIdsByClient = new();
        public readonly Dictionary<ulong, string> PlayerAvatars = new();
        public readonly Dictionary<ulong, PlayerTeam> PlayerTeams = new();
        public readonly HashSet<NetworkObject> SpawnedItems = new();
        public readonly HashSet<NetworkObject> SpawnedGifts = new();

        public MatchContext(GameRoom room)
        {
            Room = room;
            MatchSessionId = room.MatchSessionId;
            RoomId = room.RoomId;
            StartTime = room.MatchStartTime;
            SelectedMapId = room.SelectedMapId;
            foreach (RoomPlayer player in room.Players.Values)
            {
                if (player == null) continue;

                PlayerIds.Add(player.ClientId);
                PlayerIdsByClient[player.ClientId] = player.PlayerId;
                UserIdsByClient[player.ClientId] = !string.IsNullOrEmpty(player.UserId) ? player.UserId : player.PlayerId;
                PlayerAvatars[player.ClientId] = player.AvatarId;
                PlayerTeams[player.ClientId] = player.PlayerTeam;
            }
        }

        public bool ContainsPlayer(ulong clientId)
        {
            return PlayerIds.Contains(clientId);
        }
        public bool CanRemap(ulong from, ulong to) => from == to ||
            (!PlayerIds.Contains(to) && !PlayerIdsByClient.ContainsKey(to) && !UserIdsByClient.ContainsKey(to) &&
             !PlayerAvatars.ContainsKey(to) && !PlayerTeams.ContainsKey(to));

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
