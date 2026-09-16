using UnityEngine;

namespace TrollArena.Server.Room
{
    public class RoomPlayer
    {
        public ulong ClientId { get; }
        public string PlayerId { get; }

        public RoomPlayer(ulong clientId, string playerId)
        {
            ClientId = clientId;
            PlayerId = playerId;
        }
    }
}
