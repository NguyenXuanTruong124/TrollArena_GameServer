using TrollArena.Shared.Player;

namespace TrollArena.Server.Room
{
    public class RoomPlayer
    {
        private ulong clientId;
        public ulong ClientId => clientId;
        private string playerId;
        public string PlayerId => playerId;
        private bool isReady;
        public bool IsReady => isReady;
        private PlayerTeam playerTeam;
        public PlayerTeam PlayerTeam => playerTeam;

        public RoomPlayer(ulong clientId, string playerId)
        {
            this.clientId = clientId;
            this.playerId = playerId;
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
    }
}
