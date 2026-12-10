
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class MapGiftSpawnPoints : MonoBehaviour
    {
        [Header("Common Gift - Phase 1")]
        [SerializeField] private Transform[] villageGiftAnchors;

        [Header("Common Gift - Phase 2")]
        [SerializeField] private Transform[] lakeGiftAnchors;

        [Header("Special Gift")]
        [SerializeField] private Transform caveSpecialGiftAnchor;

        public Transform[] VillageGiftAnchors => villageGiftAnchors;
        public Transform[] LakeGiftAnchors => lakeGiftAnchors;
        public Transform CaveSpecialGiftAnchor => caveSpecialGiftAnchor;
    }
}
