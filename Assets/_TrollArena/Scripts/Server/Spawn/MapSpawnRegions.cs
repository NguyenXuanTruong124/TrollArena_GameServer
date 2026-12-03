using System.Collections.Generic;
using UnityEngine;

namespace TrollArena.Server.Spawn
{
    [DisallowMultipleComponent]
    public class MapSpawnRegions : MonoBehaviour
    {
        [SerializeField] private SpawnRegion[] regions;

        public IReadOnlyList<SpawnRegion> Regions => regions;

        private void Awake()
        {
            if (regions == null || regions.Length == 0)
            {
                CollectRegions();
            }
        }

        [ContextMenu("Collect Spawn Regions")]
        private void CollectRegions()
        {
            regions = GetComponentsInChildren<SpawnRegion>(true);
        }

        public SpawnRegion GetRegionById(int regionId)
        {
            if (regions == null)
                return null;

            foreach (SpawnRegion region in regions)
            {
                if (region == null)
                    continue;

                if (region.RegionId == regionId)
                    return region;
            }

            return null;
        }

        public SpawnRegion GetRegionAtPosition(Vector3 position)
        {
            if (regions == null)
                return null;

            foreach (SpawnRegion region in regions)
            {
                if (region == null || !region.isActiveAndEnabled)
                    continue;

                if (region.ContainsPosition(position))
                    return region;
            }

            return null;
        }
    }
}