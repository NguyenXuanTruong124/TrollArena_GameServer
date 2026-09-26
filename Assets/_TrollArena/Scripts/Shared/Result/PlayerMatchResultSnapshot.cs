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
        public PlayerMatchResultSnapshot(ulong clientId, int score, int rank)
        {
            this.clientId = clientId;
            this.score = score;
            this.rank = rank;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref clientId);
            serializer.SerializeValue(ref score);
            serializer.SerializeValue(ref rank);
        }

        public void SetRank(int rank)
        {
            this.rank = rank;
        }

    }
}
