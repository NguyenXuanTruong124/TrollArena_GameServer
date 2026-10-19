using System.Collections.Generic;
using UnityEngine;

namespace TrollArena.Server.Item
{
    public class ItemSpawnPositionEvaluator
    {
        private const float ReachablePlayerWeight = 10f;
        private const float DistancePenaltyWeight = 0.2f;

        public Vector3? SelectBestPosition(
            IReadOnlyList<Vector3> candidates,
            IReadOnlyList<Vector3> playerPositions,
            DynamicItemPositionSampler sampler)
        {
            if (candidates == null ||
                candidates.Count == 0 ||
                playerPositions == null ||
                playerPositions.Count == 0 ||
                sampler == null)
            {
                return null;
            }

            Vector3? bestPosition = null;
            float bestScore = float.NegativeInfinity;

            foreach (Vector3 candidate in candidates)
            {
                float score = EvaluatePosition(
                    candidate,
                    playerPositions,
                    sampler
                );

                if (score > bestScore)
                {
                    bestScore = score;
                    bestPosition = candidate;
                }
            }

            if (bestPosition.HasValue)
            {
                Debug.Log(
                    $"[ITEM POSITION] Best={bestPosition.Value} | " +
                    $"Score={bestScore:F2}"
                );
            }

            return bestPosition;
        }

        private float EvaluatePosition(
            Vector3 candidate,
            IReadOnlyList<Vector3> playerPositions,
            DynamicItemPositionSampler sampler)
        {
            int reachablePlayers = 0;
            float totalDistance = 0f;

            foreach (Vector3 playerPosition in playerPositions)
            {
                float distance = sampler.CalculatePathDistance(
                    playerPosition,
                    candidate
                );

                if (float.IsInfinity(distance) ||
                    float.IsNaN(distance))
                {
                    continue;
                }

                reachablePlayers++;
                totalDistance += distance;
            }

            if (reachablePlayers == 0)
                return float.NegativeInfinity;

            float averageDistance =
                totalDistance / reachablePlayers;

            float score =
                reachablePlayers * ReachablePlayerWeight -
                averageDistance * DistancePenaltyWeight;

            return score;
        }
    }
}