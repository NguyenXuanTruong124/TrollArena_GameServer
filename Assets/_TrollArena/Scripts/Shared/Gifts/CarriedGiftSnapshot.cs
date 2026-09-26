using Unity.Netcode;

namespace TrollArena.Shared.Gift
{
    public struct CarriedGiftSnapshot : INetworkSerializable
    {
        private int giftId;
        public int GiftId => giftId;
        private ScoringGiftType giftType;
        public ScoringGiftType GiftType => giftType;

        public CarriedGiftSnapshot(int giftId, ScoringGiftType giftType)
        {
            this.giftId = giftId;
            this.giftType = giftType;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref giftId);
            serializer.SerializeValue(ref giftType);
        }
    }
}
