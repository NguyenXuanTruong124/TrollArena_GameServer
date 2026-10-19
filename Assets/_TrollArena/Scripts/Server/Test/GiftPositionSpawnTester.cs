
using System.Collections.Generic;
using TrollArena.Server.Gift;
using UnityEngine;

namespace TrollArena.Server.Test
{
    public class GiftPositionSpawnTester : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private DynamicGiftPositionSampler sampler;
        [SerializeField] private Transform[] testPlayers;

        [Header("Test")]
        [SerializeField, Min(1)] private int testRuns = 100;
        [SerializeField, Min(1)] private int giftsPerMatch = 4;
        [SerializeField] private float minGiftDistance = 3f;
        [SerializeField] private float minPlayerDistance = 5f;

        [Header("Gizmos")]
        [SerializeField] private float markerRadius = 0.4f;

        private readonly List<Vector3> lastPositions = new();

        [ContextMenu("Test Single Spawn")]
        public void TestSingleSpawn()
        {
            RunTest(1);
        }

        [ContextMenu("Test Full Match")]
        public void TestFullMatch()
        {
            RunTest(1, true);
        }

        [ContextMenu("Test 100 Independent Matches")]
        public void TestManyMatches()
        {
            RunTest(testRuns, true);
        }

        private void RunTest(int runs, bool fullMatch = false)
        {
            lastPositions.Clear();

            if (sampler == null)
            {
                Debug.LogError("[POSITION TEST] Missing sampler.");
                return;
            }

            List<Vector3> players = new();

            if (testPlayers != null)
            {
                foreach (Transform player in testPlayers)
                {
                    if (player != null)
                        players.Add(player.position);
                }
            }

            if (players.Count == 0)
            {
                Debug.LogError("[POSITION TEST] No test players.");
                return;
            }

            int requested = 0;
            int accepted = 0;
            int noCandidate = 0;
            int invalidDistance = 0;
            int unreachable = 0;
            int completeMatches = 0;

            int countPerRun = fullMatch ? giftsPerMatch : 1;

            for (int run = 0; run < runs; run++)
            {
                // Reset each match. Do not fill the map forever.
                List<Vector3> spawned = new();
                bool complete = true;

                for (int slot = 0; slot < countPerRun; slot++)
                {
                    requested++;

                    List<Vector3> candidates =
                        sampler.GenerateCandidates(players, spawned);

                    if (candidates == null || candidates.Count == 0)
                    {
                        noCandidate++;
                        complete = false;
                        continue;
                    }

                    bool found = false;

                    foreach (Vector3 candidate in candidates)
                    {
                        if (TooClose(candidate, players, minPlayerDistance) ||
                            TooClose(candidate, spawned, minGiftDistance))
                        {
                            invalidDistance++;
                            continue;
                        }

                        bool reachable = false;

                        foreach (Vector3 player in players)
                        {
                            float pathDistance =
                                sampler.CalculatePathDistance(
                                    player, candidate);

                            if (!float.IsInfinity(pathDistance) &&
                                !float.IsNaN(pathDistance))
                            {
                                reachable = true;
                                break;
                            }
                        }

                        if (!reachable)
                        {
                            unreachable++;
                            continue;
                        }

                        spawned.Add(candidate);
                        accepted++;
                        found = true;
                        break;
                    }

                    if (!found)
                        complete = false;
                }

                if (complete)
                    completeMatches++;

                // Only visualize the last match.
                lastPositions.Clear();
                lastPositions.AddRange(spawned);
            }

            float successRate = requested > 0
                ? 100f * accepted / requested
                : 0f;

            Debug.Log(
                "[POSITION TEST] RESULT\n" +
                $"Matches: {runs}\n" +
                $"Requested gifts: {requested}\n" +
                $"Accepted gifts: {accepted}\n" +
                $"Spawn success: {successRate:F1}%\n" +
                $"Complete matches: {completeMatches}/{runs}\n" +
                $"No candidates: {noCandidate}\n" +
                $"Rejected distance: {invalidDistance}\n" +
                $"Rejected path: {unreachable}"
            );
        }

        private static bool TooClose(
            Vector3 position,
            List<Vector3> others,
            float minimum)
        {
            foreach (Vector3 other in others)
            {
                if (Vector3.Distance(position, other) < minimum)
                    return true;
            }

            return false;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.green;

            foreach (Vector3 position in lastPositions)
                Gizmos.DrawSphere(position, markerRadius);

            if (testPlayers == null)
                return;

            Gizmos.color = Color.cyan;

            foreach (Transform player in testPlayers)
            {
                if (player == null)
                    continue;

                Gizmos.DrawWireSphere(
                    player.position,
                    minPlayerDistance);
            }
        }
    }
}
