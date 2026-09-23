using TrollArena.Shared.Gift;

namespace TrollArena.Server.Gift
{
    public class DepositedGift
    {
        private int giftId;
        public int GiftId => giftId;
        private ScoringGiftType giftType;
        public ScoringGiftType GiftType => giftType;
        
        public DepositedGift(int giftId, ScoringGiftType type)
        {
            this.giftId = giftId;
            this.giftType = type;
        }
    }
}
