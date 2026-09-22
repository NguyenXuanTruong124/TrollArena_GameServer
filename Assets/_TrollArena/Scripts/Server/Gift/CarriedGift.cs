using TrollArena.Shared.Gift;

namespace TrollArena.Server.Gift
{
    public class CarriedGift
    {
        private int giftId;
        public int GiftId => giftId;
        private ScoringGiftType giftType;
        public ScoringGiftType GiftType => giftType;

        public CarriedGift(int giftId, ScoringGiftType giftType)
        {
            if(giftId > 0) this.giftId = giftId;
            if (giftType != ScoringGiftType.NONE) this.giftType = giftType;
        }
    }
}
