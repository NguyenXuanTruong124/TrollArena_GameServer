using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Result
{
    public struct PlayerMatchResultSnapshot : INetworkSerializable
    {
        private ulong clientId;
        public ulong ClientId => clientId;
        private int score;
        public int Score => score;
        private int rank;
        public int Rank => rank;
        private string playerId;
        public string PlayerId => playerId;
        private string avatarId;
        public string AvatarId => avatarId;
        private PlayerTeam playerTeam;
        public PlayerTeam PlayerTeam => playerTeam;
        public PlayerMatchResultSnapshot(ulong clientId, int score, int rank, string playerId, string avatarId, PlayerTeam playerTeam)
        {
            this.clientId = clientId;
            this.score = score;
            this.rank = rank;
            this.playerId = playerId;
            this.avatarId = avatarId;
            this.playerTeam = playerTeam;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            if (serializer.IsWriter)
            {
                if (playerId == null) playerId = "";
                if (avatarId == null) avatarId = "avatar_01";
            }
            serializer.SerializeValue(ref clientId);
            serializer.SerializeValue(ref score);
            serializer.SerializeValue(ref rank);
            serializer.SerializeValue(ref playerId);
            serializer.SerializeValue(ref avatarId);
            serializer.SerializeValue(ref playerTeam);
        }

        public void SetRank(int rank)
        {
            this.rank = rank;
        }

    }
}
