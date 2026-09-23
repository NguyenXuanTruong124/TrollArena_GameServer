
namespace TrollArena.Server.Gift
{
    public class DepositResult
    {
        private ulong clientId;
        public ulong ClientId => clientId;
        private int baseId;
        public int BaseId => baseId;
        private DepositedGift[] depositedGifts;
        public DepositedGift[] DepositedGifts => depositedGifts;
        public int Count => depositedGifts?.Length ?? 0;

        public DepositResult(ulong clientId, int baseId, DepositedGift[] depositedGifts)
        {
            this.clientId = clientId;
            this.baseId = baseId;
            this.depositedGifts = depositedGifts;
        }
    }
}
