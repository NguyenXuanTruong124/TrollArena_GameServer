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
        private string userId;
        public string UserId => userId;
        private bool isReady;
        public bool IsReady => isReady;
        private PlayerTeam playerTeam;
        public PlayerTeam PlayerTeam => playerTeam;
        public RoomPlayerPhase Phase { get; private set; }

        public RoomPlayer(ulong clientId, string playerId, string avatarId = "avatar_01", string userId = "")
        {
            this.clientId = clientId;
            this.playerId = playerId;
            this.avatarId = string.IsNullOrEmpty(avatarId) ? "avatar_01" : avatarId;
            this.userId = userId ?? "";
            this.isReady = false;
            this.playerTeam = PlayerTeam.NONE;
            this.Phase = RoomPlayerPhase.IN_LOBBY;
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

        public ulong PreviousClientId { get; private set; }

        public void UpdateClientId(ulong newClientId)
        {
            this.PreviousClientId = this.clientId;
            this.clientId = newClientId;
        }

        public void ReturnToLobby()
        {
            Phase = RoomPlayerPhase.IN_LOBBY;
        }

        public void ViewResult()
        {
            Phase = RoomPlayerPhase.VIEWING_RESULT;
        }
    }
}
