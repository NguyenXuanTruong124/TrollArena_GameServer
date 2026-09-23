using System;
using Unity.Netcode;

namespace TrollArena.Shared.Gift
{
    public struct PlayerCarrySnapshot : INetworkSerializable
    {
        private ulong clientId;
        public ulong ClientId => clientId;
        private CarriedGiftSnapshot[] carriedGiftSnapshots;
        public CarriedGiftSnapshot[] CarriedGiftSnapshots => carriedGiftSnapshots;
        public int Count => carriedGiftSnapshots?.Length ?? 0;

        public PlayerCarrySnapshot(ulong clientId, CarriedGiftSnapshot[] carriedGiftSnapshots)
        {
            this.clientId = clientId;
            this.carriedGiftSnapshots = carriedGiftSnapshots ?? Array.Empty<CarriedGiftSnapshot>();
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref clientId);
            int giftCount = carriedGiftSnapshots?.Length ?? 0;
            serializer.SerializeValue(ref giftCount);
            if (serializer.IsReader)
            {
                carriedGiftSnapshots = new CarriedGiftSnapshot[giftCount];
            }
            for (int i = 0; i < giftCount; i++)
            {
                serializer.SerializeValue(ref carriedGiftSnapshots[i]);
            }

        }
    }
}
