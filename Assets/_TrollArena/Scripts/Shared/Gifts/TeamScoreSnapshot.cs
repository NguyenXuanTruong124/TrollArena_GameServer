using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Gift
{
    public struct TeamScoreSnapshot : INetworkSerializable
    {
        private PlayerTeam team;
        public PlayerTeam Team => team;
        private int score;
        public int Score => score;

        public TeamScoreSnapshot(PlayerTeam team, int score)
        {
            this.team = team;
            this.score = score;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref team);
            serializer.SerializeValue(ref score);
        }
    }
}
