using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Item
{
    public class WeightedItemSelector
    {
        public ItemSpawnDefinition Select(
            IReadOnlyList<ItemSpawnDefinition> definitions,
            IReadOnlyDictionary<NetworkObject, int> activeCounts)
        {
            int totalWeight = 0;

            foreach (ItemSpawnDefinition item in definitions)
            {
                if (item == null || item.prefab == null ||
                    item.spawnWeight <= 0)
                    continue;

                activeCounts.TryGetValue(item.prefab, out int count);

                if (count >= item.maxActive)
                    continue;

                totalWeight += item.spawnWeight;
            }

            if (totalWeight <= 0)
                return null;

            int randomValue = Random.Range(0, totalWeight);

            foreach (ItemSpawnDefinition item in definitions)
            {
                if (item == null || item.prefab == null ||
                    item.spawnWeight <= 0)
                    continue;

                activeCounts.TryGetValue(item.prefab, out int count);

                if (count >= item.maxActive)
                    continue;

                randomValue -= item.spawnWeight;

                if (randomValue < 0)
                    return item;
            }

            return null;
        }
    }
}