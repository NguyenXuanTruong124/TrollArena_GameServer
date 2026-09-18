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

        public RoomPlayerSnapshot() { }
        public RoomPlayerSnapshot(ulong clientId, string playerId, bool isReady)
        {
            this.clientId = clientId;
            this.playerId = playerId;
            this.isReady = isReady;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref clientId);
            serializer.SerializeValue(ref playerId);
            serializer.SerializeValue(ref isReady);
        }
    }
}
