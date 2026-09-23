using System.Collections.Generic;
using TrollArena.Server.Gift;

namespace TrollArena.Server.Gift
{
    public class PlayerCarryState
    {
        private ulong clientId;
        public ulong ClientId => clientId;
        private readonly Dictionary<int, CarriedGift> gifts = new();
        public int Count => gifts.Count;
        public IEnumerable<CarriedGift> Gifts => gifts.Values;
        public PlayerCarryState(ulong clientId)
        {
            this.clientId = clientId;
        }

        public bool AddGift(CarriedGift gift)
        {
            if (gift == null) return false;
            if (gift.GiftId <= 0) return false;

            if (gifts.ContainsKey(gift.GiftId)) return false;
            gifts.Add(gift.GiftId, gift);
            return true;
        }

        public bool RemoveGift(int giftId)
        {
            if (giftId <= 0) return false;
            return gifts.Remove(giftId);
        }

        public bool TryGetGift(int giftId, out CarriedGift gift)
        {
            gift = null;
            if (giftId <= 0) return false;
            if (!gifts.TryGetValue(giftId, out gift)) return false;
            return true;
        }

        public void Clear()
        {
            gifts.Clear();
        }
    }
}
