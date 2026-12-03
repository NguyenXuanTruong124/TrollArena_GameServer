using System.Collections.Generic;
using UnityEngine;

namespace TrollArena.Server.Spawn
{
    public static class ResourceMigrationPolicy
    {
        public static int GetTargetCount(
            int totalCount,
            float targetRatio)
        {
            if (totalCount <= 0)
                return 0;

            return Mathf.Clamp(
                Mathf.CeilToInt(
                    totalCount * Mathf.Clamp01(targetRatio)
                ),
                0,
                totalCount
            );
        }

        public static bool IsNearPlayer(
            Vector3 position,
            IReadOnlyList<Vector3> playerPositions,
            float protectionRadius)
        {
            if (playerPositions == null ||
                playerPositions.Count == 0)
            {
                return true;
            }

            float radiusSqr =
                protectionRadius * protectionRadius;

            foreach (Vector3 playerPosition in playerPositions)
            {
                Vector3 delta = position - playerPosition;
                delta.y = 0f;

                if (delta.sqrMagnitude <= radiusSqr)
                    return true;
            }

            return false;
        }
    }
}