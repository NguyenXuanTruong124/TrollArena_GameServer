using System;
using System.Collections.Generic;
using TrollArena.Server.Gift;

namespace TrollArena.Server.Gift
{
    public class PlayerCarryState
    {
        public const int MaxCarryCount = 6;
        private ulong clientId;
        public ulong ClientId => clientId;
        private readonly Dictionary<int, CarriedGift> gifts = new();
        public int Count => gifts.Count;
        public IEnumerable<CarriedGift> Gifts => gifts.Values;
        private int totalWeight;
        public int TotalWeight => totalWeight;
        public bool IsFull => Count >= MaxCarryCount;
        public PlayerCarryState(ulong clientId)
        {
            this.clientId = clientId;
        }

        public bool AddGift(CarriedGift gift)
        {
            if (gift == null) return false;
            if (gift.GiftId <= 0) return false;
            if(gift.Weight < 0) return false;
            if (gifts.ContainsKey(gift.GiftId)) return false;
            gifts.Add(gift.GiftId, gift);
            totalWeight += gift.Weight;
            return true;
        }

        public bool RemoveGift(int giftId)
        {
            if (giftId <= 0) return false;
            if(!gifts.TryGetValue(giftId, out CarriedGift gift)) return false;
            if(gift == null) return false;
            if(gifts.Remove(giftId))
            {
                totalWeight -= gift.Weight;
                return true;
            }
            return false;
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
            totalWeight = 0;
        }
    }
}
