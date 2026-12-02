
using System.Collections.Generic;
using UnityEngine;

namespace TrollArena.Server.Spawn
{
    public enum SpawnResourceType
    {
        Gift,
        Item,
        Buff
    }

    [DisallowMultipleComponent]
    public class WeightedRegionSelector : MonoBehaviour
    {
        [Header("Gift Region Weights")]
        [SerializeField] private float giftPrimaryWeight = 85f;
        [SerializeField] private float giftSecondaryWeight = 10f;
        [SerializeField] private float giftOtherWeight = 5f;

        [Header("Item Region Weights")]
        [SerializeField] private float itemPrimaryWeight = 75f;
        [SerializeField] private float itemSecondaryWeight = 15f;
        [SerializeField] private float itemOtherWeight = 10f;

        [Header("Buff Region Weights")]
        [SerializeField] private float buffPrimaryWeight = 60f;
        [SerializeField] private float buffSecondaryWeight = 25f;
        [SerializeField] private float buffOtherWeight = 15f;

        [Header("Debug")]
        [SerializeField] private bool debugLog = true;

        private readonly List<SpawnRegion> candidates = new();
        private readonly List<float> weights = new();

        public bool TrySelectRegion(
            MapSpawnRegions mapRegions,
            SpawnRegion primaryRegion,
            SpawnRegion secondaryRegion,
            SpawnResourceType resourceType,
            out SpawnRegion selectedRegion)
        {
            selectedRegion = null;

            if (mapRegions == null ||
                mapRegions.Regions == null ||
                primaryRegion == null)
            {
                return false;
            }

            candidates.Clear();
            weights.Clear();

            GetResourceWeights(
                resourceType,
                out float primaryWeight,
                out float secondaryWeight,
                out float otherWeight
            );

            int otherRegionCount = 0;

            foreach (SpawnRegion region in mapRegions.Regions)
            {
                if (!IsRegionAllowed(region, resourceType))
                    continue;

                if (region != primaryRegion &&
                    region != secondaryRegion)
                {
                    otherRegionCount++;
                }
            }

            float totalWeight = 0f;

            foreach (SpawnRegion region in mapRegions.Regions)
            {
                if (!IsRegionAllowed(region, resourceType))
                    continue;

                if (candidates.Contains(region))
                    continue;

                float weight;

                if (region == primaryRegion)
                {
                    weight = primaryWeight;
                }
                else if (region == secondaryRegion)
                {
                    weight = secondaryWeight;
                }
                else
                {
                    weight = otherRegionCount > 0
                        ? otherWeight / otherRegionCount
                        : 0f;
                }

                weight = Mathf.Max(0f, weight);

                if (weight <= 0f)
                    continue;

                candidates.Add(region);
                weights.Add(weight);

                totalWeight += weight;
            }

            if (candidates.Count == 0 || totalWeight <= 0f)
                return false;

            float roll = Random.value * totalWeight;
            float cumulativeWeight = 0f;

            for (int i = 0; i < candidates.Count; i++)
            {
                cumulativeWeight += weights[i];

                if (roll < cumulativeWeight ||
                    i == candidates.Count - 1)
                {
                    selectedRegion = candidates[i];

                    if (debugLog)
                    {
                        float probability =
                            weights[i] / totalWeight * 100f;

                        Debug.Log(
                            $"[REGION SELECTOR] " +
                            $"Resource={resourceType} | " +
                            $"Selected={selectedRegion.RegionName} | " +
                            $"Probability={probability:F1}%"
                        );
                    }

                    return true;
                }
            }

            return false;
        }

        private bool IsRegionAllowed(
            SpawnRegion region,
            SpawnResourceType resourceType)
        {
            if (region == null || !region.isActiveAndEnabled)
                return false;

            switch (resourceType)
            {
                case SpawnResourceType.Gift:
                    return region.AllowGift;

                case SpawnResourceType.Item:
                    return region.AllowItem;

                case SpawnResourceType.Buff:
                    return region.AllowBuff;

                default:
                    return false;
            }
        }

        private void GetResourceWeights(
            SpawnResourceType resourceType,
            out float primary,
            out float secondary,
            out float other)
        {
            switch (resourceType)
            {
                case SpawnResourceType.Gift:
                    primary = giftPrimaryWeight;
                    secondary = giftSecondaryWeight;
                    other = giftOtherWeight;
                    break;

                case SpawnResourceType.Item:
                    primary = itemPrimaryWeight;
                    secondary = itemSecondaryWeight;
                    other = itemOtherWeight;
                    break;

                case SpawnResourceType.Buff:
                    primary = buffPrimaryWeight;
                    secondary = buffSecondaryWeight;
                    other = buffOtherWeight;
                    break;

                default:
                    primary = 0f;
                    secondary = 0f;
                    other = 0f;
                    break;
            }
        }
    }
}
