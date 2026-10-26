using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Session
{
    public class PlayerSession
    {
        public ulong ClientId { get; }
        public string PlayerId { get; }
        public string AvatarId { get; }
        public NetworkObject PlayerObject { get; set; }

        public PlayerSession(
            ulong clientId,
            string playerId,
            string avatarId = "avatar_01")
        {
            ClientId = clientId;
            PlayerId = playerId;
            AvatarId = string.IsNullOrEmpty(avatarId) ? "avatar_01" : avatarId;
        }
    }
}
