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
        private readonly List<int> giftOrder = new();
        public int Count => gifts.Count;
        //public IEnumerable<CarriedGift> Gifts => gifts.Values;
        public IEnumerable<CarriedGift> Gifts
        {
            get
            {
                foreach (int giftId in giftOrder)
                {
                    if (gifts.TryGetValue(giftId, out CarriedGift gift))
                    {
                        yield return gift;
                    }
                }
            }
        }
        private int totalWeight;
        public int TotalWeight => totalWeight;
        public bool IsFull => Count >= MaxCarryCount;
        public PlayerCarryState(ulong clientId)
        {
            this.clientId = clientId;
        }
        internal void UpdateClientId(ulong newClientId)
        {
            clientId = newClientId;
        }

        public bool AddGift(CarriedGift gift)
        {
            if (gift == null) return false;
            if (gift.GiftId <= 0) return false;
            if(gift.Weight < 0) return false;
            if (gifts.ContainsKey(gift.GiftId)) return false;
            gifts.Add(gift.GiftId, gift);
            giftOrder.Add(gift.GiftId);
            totalWeight += gift.Weight;
            return true;
        }
        public int GetGiftIndex(int giftId)
        {
            return giftOrder.IndexOf(giftId);
        }

        public bool InsertGift(CarriedGift gift, int index)
        {
            if (index < 0 || index > giftOrder.Count)
                return false;

            if (IsFull)
                return false;

            if (!AddGift(gift))
                return false;

            giftOrder.RemoveAt(giftOrder.Count - 1);
            giftOrder.Insert(index, gift.GiftId);

            return true;
        }
        public bool RemoveGift(int giftId)
        {
            if (giftId <= 0) return false;
            if(!gifts.TryGetValue(giftId, out CarriedGift gift)) return false;
            if(gift == null) return false;
            if(gifts.Remove(giftId))
            {
                giftOrder.Remove(giftId);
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
            giftOrder.Clear();
            totalWeight = 0;
        }
    }
}
