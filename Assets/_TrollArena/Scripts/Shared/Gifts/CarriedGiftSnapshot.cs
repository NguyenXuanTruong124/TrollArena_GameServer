using Unity.Netcode;

namespace TrollArena.Shared.Gift
{
    public struct CarriedGiftSnapshot : INetworkSerializable
    {
        private int giftId;
        public int GiftId => giftId;
        private ScoringGiftType giftType;
        public ScoringGiftType GiftType => giftType;
        private int weight;
        public int Weight => weight;

        public CarriedGiftSnapshot(int giftId, ScoringGiftType giftType, int weight)
        {
            this.giftId = giftId;
            this.giftType = giftType;
            this.weight = weight;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref giftId);
            serializer.SerializeValue(ref giftType);
            serializer.SerializeValue(ref weight);
        }
    }
}
