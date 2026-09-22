

using UnityEngine;

namespace TrollArena.Shared.Gift
{
    [CreateAssetMenu(
        fileName = "ScoringGiftData",
        menuName = "TrollArena/Gift/Scoring Gift Data"
    )]
    public class ScoringGiftData : ScriptableObject
    {
        [SerializeField] private ScoringGiftType giftType;
        public ScoringGiftType GiftType => giftType;
        [SerializeField] private int baseScore;
        public int BaseScore => baseScore;
        [SerializeField] private float weight;
        public float Weight => weight;
    }
}
