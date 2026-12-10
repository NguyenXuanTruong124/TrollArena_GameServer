using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Session
{
    public class PlayerSession
    {
        public ulong ClientId { get; }
        public string PlayerId { get; }
        public string AvatarId { get; private set; }
        public string UserId { get; }
        public NetworkObject PlayerObject { get; set; }
        public bool HasRequestedPermanentLeave { get; private set; }
        public PlayerSession(
            ulong clientId,
            string playerId,
            string avatarId = "avatar_01",
            string userId = "")
        {
            ClientId = clientId;
            PlayerId = playerId;
            AvatarId = string.IsNullOrEmpty(avatarId) ? "avatar_01" : avatarId;
            UserId = userId ?? "";
        }

        public void SetAvatarId(string avatarId)
        {
            AvatarId = string.IsNullOrEmpty(avatarId) ? "avatar_01" : avatarId;
        }
        public void MarkPermanentLeaveRequested()
        {
            HasRequestedPermanentLeave = true;
        }
        public void ResetPermanentLeaveRequest()
        {
            HasRequestedPermanentLeave = false;
        }
    }
}
