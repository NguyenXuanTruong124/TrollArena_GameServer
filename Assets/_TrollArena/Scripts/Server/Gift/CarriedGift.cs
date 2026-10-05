using TrollArena.Shared.Gift;

namespace TrollArena.Server.Gift
{
    public class CarriedGift
    {
        private int giftId;
        public int GiftId => giftId;
        private ScoringGiftType giftType;
        public ScoringGiftType GiftType => giftType;
        private int weight;
        public int Weight => weight;

        public CarriedGift(int giftId, ScoringGiftType giftType, int weight)
        {
            if(giftId > 0) this.giftId = giftId;
            if (giftType != ScoringGiftType.NONE) this.giftType = giftType;
            if (weight >= 0) this.weight = weight;
        }
    }
}
