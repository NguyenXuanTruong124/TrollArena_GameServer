using UnityEngine;

namespace TrollArena.Server.Room
{
    public class RoomPlayer
    {
        public ulong ClientId { get; }
        public string PlayerId { get; }

        public bool IsReady { get; private set; }

        public RoomPlayer(ulong clientId, string playerId)
        {
            ClientId = clientId;
            PlayerId = playerId;
            IsReady = false;
        }

        public void SetReady(bool isReady)
        {
            IsReady = isReady;
        }
    }
}
