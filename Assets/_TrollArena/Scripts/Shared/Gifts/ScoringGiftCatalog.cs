using System.Collections.Generic;
using UnityEngine;

namespace TrollArena.Shared.Gift
{
    public class ScoringGiftCatalog : MonoBehaviour
    {
        [SerializeField] private ScoringGiftData[] giftDataList;
        private Dictionary<ScoringGiftType, ScoringGiftData> giftDatas;

        private void Awake()
        {
            giftDatas = new();
            foreach (ScoringGiftData giftData in giftDataList)
            {
                if (giftData == null || giftData.GiftType == ScoringGiftType.NONE) continue;
                if (giftDatas.ContainsKey(giftData.GiftType)) continue;
                if(giftData.Weight < 0) continue;
                giftDatas.Add(giftData.GiftType, giftData);
            }
        }

        public bool TryGetGiftData(ScoringGiftType giftType, out ScoringGiftData data)
        {
            data = null;
            if (giftType == ScoringGiftType.NONE) return false;
            if (!giftDatas.TryGetValue(giftType, out data)) return false;
            if(data.Weight < 0) return false;
            return true;
        }
    }
}
