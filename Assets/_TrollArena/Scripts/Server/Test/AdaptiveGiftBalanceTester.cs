
using System.Collections.Generic;
using TrollArena.Shared.Gift;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class AdaptiveGiftBalanceTester : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private DynamicGiftPositionSampler sampler;
        [SerializeField] private AdaptiveGiftSelector selector;
        [SerializeField] private Transform playerA;
        [SerializeField] private Transform playerB;

        [Header("Gift Catalog")]
        [SerializeField] private ScoringGiftCatalog catalog;

        [Header("Simulation")]
        [SerializeField, Min(100)] private int iterations = 5000;
        [SerializeField] private float highValueThreshold = 0.7f;

        [Header("Combo Test")]
        [SerializeField]
        private ScoringGiftType comboTargetType =
            ScoringGiftType.FOOD;

        private class Stats
        {
            public int Total;
            public int HighNearA;
            public int HighNearB;
            public int ComboNearA;
            public int ComboNearB;
            public int Failed;
        }

        [ContextMenu("Run Balance Simulation")]
        public void RunBalanceSimulation()
        {
            if (sampler == null || selector == null ||
                playerA == null || playerB == null ||
                catalog == null)
            {
                Debug.LogError(
                    "[BALANCE TEST] Missing references.");
                return;
            }

            Vector3 posA = playerA.position;
            Vector3 posB = playerB.position;

            List<Vector3> playerPositions = new()
            {
                posA, posB
            };

            // Generate the same candidate positions for all scenarios.
            List<Vector3> positions =
                sampler.GenerateCandidates(
                    playerPositions,
                    new List<Vector3>());

            if (positions == null || positions.Count == 0)
            {
                Debug.LogError(
                    "[BALANCE TEST] No valid positions.");
                return;
            }

            List<AdaptiveGiftSelector.GiftData> gifts = new();
            int maxScore = 1;

            ScoringGiftType[] types =
            {
                ScoringGiftType.EDUCATION_BOOK,
                ScoringGiftType.FOOD,
                ScoringGiftType.WINTER_CLOTHES_BOX,
                ScoringGiftType.NOTEBOOK_PACKAGE,
                ScoringGiftType.MEDICAL_SUPPLIES,
                ScoringGiftType.TOY
            };

            foreach (ScoringGiftType type in types)
            {
                if (!catalog.TryGetGiftData(
                    type, out ScoringGiftData data) ||
                    data == null)
                    continue;

                maxScore = Mathf.Max(maxScore, data.BaseScore);

                gifts.Add(new AdaptiveGiftSelector.GiftData
                {
                    Type = type,
                    BaseScore = data.BaseScore,
                    BaseWeight = 1f
                });
            }

            if (gifts.Count == 0)
            {
                Debug.LogError(
                    "[BALANCE TEST] Catalog has no gift data.");
                return;
            }

            // Client IDs here are simulated, not real NGO IDs.
            ulong idA = 10001;
            ulong idB = 10002;

            List<AdaptiveGiftSelector.PlayerData> players = new()
            {
                new AdaptiveGiftSelector.PlayerData
                {
                    ClientId = idA,
                    Position = posA,
                    Score = 0
                },
                new AdaptiveGiftSelector.PlayerData
                {
                    ClientId = idB,
                    Position = posB,
                    Score = 0
                }
            };

            // Scenario 1: Equal scores, no combo.
            Stats equal = Simulate(
                positions, players, gifts, maxScore,
                idA, idB, false);

            // Scenario 2: A leads B.
            players[0].Score = 100;
            players[1].Score = 0;

            Stats leader = Simulate(
                positions, players, gifts, maxScore,
                idA, idB, false);

            // Scenario 3: A leads and is close to a combo.
            Stats combo = Simulate(
                positions, players, gifts, maxScore,
                idA, idB, true);

            Debug.Log(
                "[BALANCE TEST] RESULTS\n" +
                $"Candidates: {positions.Count}\n" +
                $"Iterations per scenario: {iterations}\n\n" +
                Format("Equal scores", equal) +
                Format("A leads", leader) +
                Format("A leads + combo risk", combo)
            );
        }

        private Stats Simulate(
            List<Vector3> positions,
            List<AdaptiveGiftSelector.PlayerData> players,
            List<AdaptiveGiftSelector.GiftData> gifts,
            int maxGiftScore,
            ulong idA,
            ulong idB,
            bool enableComboRisk)
        {
            Stats stats = new();

            Vector3 posA = players[0].Position;
            Vector3 posB = players[1].Position;

            Dictionary<ScoringGiftType, int> giftScores = new();

            foreach (var gift in gifts)
                giftScores[gift.Type] = gift.BaseScore;

            for (int i = 0; i < iterations; i++)
            {
                AdaptiveGiftSelector.Candidate selected =
                    selector.Select(
                        positions,
                        players,
                        gifts,
                        sampler,
                        (clientId, giftType) =>
                        {
                            if (enableComboRisk &&
                                clientId == idA &&
                                giftType == comboTargetType)
                                return 1f;

                            return 0f;
                        });

                if (selected == null)
                {
                    stats.Failed++;
                    continue;
                }

                stats.Total++;

                float distanceA =
                    sampler.CalculatePathDistance(
                        posA, selected.Position);

                float distanceB =
                    sampler.CalculatePathDistance(
                        posB, selected.Position);

                // Assign to the nearest reachable player.
                if (float.IsInfinity(distanceA) &&
                    float.IsInfinity(distanceB))
                    continue;

                bool nearA = distanceA <= distanceB;

                giftScores.TryGetValue(
                    selected.Type, out int baseScore);

                bool highValue =
                    (float)baseScore / maxGiftScore >=
                    highValueThreshold;

                if (nearA)
                {
                    if (highValue) stats.HighNearA++;

                    if (selected.Type == comboTargetType)
                        stats.ComboNearA++;
                }
                else
                {
                    if (highValue) stats.HighNearB++;

                    if (selected.Type == comboTargetType)
                        stats.ComboNearB++;
                }
            }

            return stats;
        }

        private static string Format(string name, Stats s)
        {
            float divisor = Mathf.Max(1, s.Total);

            return
                $"--- {name} ---\n" +
                $"Selections: {s.Total}\n" +
                $"Failed: {s.Failed}\n" +
                $"High-value near A: " +
                $"{100f * s.HighNearA / divisor:F2}%\n" +
                $"High-value near B: " +
                $"{100f * s.HighNearB / divisor:F2}%\n" +
                $"Combo target near A: " +
                $"{100f * s.ComboNearA / divisor:F2}%\n" +
                $"Combo target near B: " +
                $"{100f * s.ComboNearB / divisor:F2}%\n\n";
        }
    }
}
