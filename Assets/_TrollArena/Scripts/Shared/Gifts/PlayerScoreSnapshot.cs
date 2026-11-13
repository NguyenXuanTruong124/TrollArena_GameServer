using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Gift
{
    public class PlayerScoreSnapshot : INetworkSerializable
    {
        private ulong clientId;
        public ulong ClientId => clientId;
        private int totalScore;
        public int TotalScore => totalScore;

        public PlayerScoreSnapshot() { }

        public PlayerScoreSnapshot(ulong clientId, int totalScore)
        {
            this.clientId = clientId;
            this.totalScore = totalScore;
        }
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref clientId);
            serializer.SerializeValue(ref totalScore);
        }
    }
}
