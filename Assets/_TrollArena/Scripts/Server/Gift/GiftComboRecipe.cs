
using System;
using TrollArena.Shared.Gift;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    [Serializable]
    public class GiftComboRecipe
    {
        [SerializeField] private string comboName;
        [SerializeField] private ScoringGiftType[] requiredGifts;
        [SerializeField, Min(0)] private int bonusScore;

        public string ComboName => comboName;
        public ScoringGiftType[] RequiredGifts => requiredGifts;
        public int BonusScore => bonusScore;
    }
}
