using TrollArena.Shared.Player;

namespace TrollArena.Server.Room
{
    public class RoomPlayer
    {
        private ulong clientId;
        public ulong ClientId => clientId;
        private string playerId;
        public string PlayerId => playerId;
        private string avatarId;
        public string AvatarId => avatarId;
        private bool isReady;
        public bool IsReady => isReady;
        private PlayerTeam playerTeam;
        public PlayerTeam PlayerTeam => playerTeam;

        public RoomPlayer(ulong clientId, string playerId, string avatarId = "avatar_01")
        {
            this.clientId = clientId;
            this.playerId = playerId;
            this.avatarId = string.IsNullOrEmpty(avatarId) ? "avatar_01" : avatarId;
            this.isReady = false;
            this.playerTeam = PlayerTeam.NONE;
        }

        public void SetReady(bool isReady)
        {
            this.isReady = isReady;
        }

        public void SetPlayerTeam(PlayerTeam playerTeam) 
        {
            this.playerTeam = playerTeam;
        }

        public void SetAvatarId(string newAvatarId)
        {
            this.avatarId = string.IsNullOrEmpty(newAvatarId) ? "avatar_01" : newAvatarId;
        }
    }
}
