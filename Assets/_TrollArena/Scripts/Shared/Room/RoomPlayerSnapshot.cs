using TrollArena.Shared.Player;
using Unity.Netcode;

namespace TrollArena.Shared.Room
{
    public class RoomPlayerSnapshot : INetworkSerializable
    {
        private ulong clientId;
        public ulong ClientId => clientId;
        private string playerId;
        public string PlayerId => playerId;
        private bool isReady;
        public bool IsReady => isReady;
        private PlayerTeam playerTeam;
        public PlayerTeam PlayerTeam => playerTeam;
        private string avatarId;
        public string AvatarId => avatarId;

        public RoomPlayerSnapshot() { }
        public RoomPlayerSnapshot(ulong clientId, string playerId, bool isReady, PlayerTeam playerTeam, string avatarId = "avatar_01")
        {
            this.clientId = clientId;
            this.playerId = playerId;
            this.isReady = isReady;
            this.playerTeam = playerTeam;
            this.avatarId = string.IsNullOrEmpty(avatarId) ? "avatar_01" : avatarId;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref clientId);
            serializer.SerializeValue(ref playerId);
            serializer.SerializeValue(ref isReady);
            serializer.SerializeValue(ref playerTeam);
            serializer.SerializeValue(ref avatarId);
        }
    }
}
