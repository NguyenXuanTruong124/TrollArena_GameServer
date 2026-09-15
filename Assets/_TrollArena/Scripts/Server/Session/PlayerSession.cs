using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Session
{
    public class PlayerSession
    {
        public ulong ClientId { get; }
        public string PlayerId { get; }
        public NetworkObject PlayerObject { get; set; }

        public PlayerSession(
            ulong clientId,
            string playerId)
        {
            ClientId = clientId;
            PlayerId = playerId;
        }
    }
}
