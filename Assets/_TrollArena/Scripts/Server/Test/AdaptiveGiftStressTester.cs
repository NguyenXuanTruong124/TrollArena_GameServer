
using System.Collections.Generic;
using TrollArena.Shared.Gift;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class AdaptiveGiftStressTester : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private DynamicGiftPositionSampler sampler;
        [SerializeField] private AdaptiveGiftSelector selector;
        [SerializeField] private ScoringGiftCatalog catalog;

        [Header("Four Player Spawn Areas")]
        [SerializeField] private Transform[] playerAreas;

        [Header("Settings")]
        [SerializeField, Min(1)] private int scenarios = 30;
        [SerializeField, Min(1)] private int iterationsPerScenario = 1000;
        [SerializeField] private float randomPositionRadius = 8f;
        [SerializeField, Range(0f, 1f)]
        private float highValueThreshold = 0.7f;

        private readonly ScoringGiftType[] giftTypes =
        {
            ScoringGiftType.EDUCATION_BOOK,
            ScoringGiftType.FOOD,
            ScoringGiftType.WINTER_CLOTHES_BOX,
            ScoringGiftType.NOTEBOOK_PACKAGE,
            ScoringGiftType.MEDICAL_SUPPLIES,
            ScoringGiftType.TOY
        };

        [ContextMenu("Run Adaptive Stress Test")]
        public void RunTest()
        {
            if (sampler == null || selector == null ||
                catalog == null || playerAreas == null ||
                playerAreas.Length < 4)
            {
                Debug.LogError("[STRESS] Missing references.");
                return;
            }

            List<AdaptiveGiftSelector.GiftData> gifts = new();
            int maxGiftScore = 1;

            foreach (var type in giftTypes)
            {
                if (!catalog.TryGetGiftData(
                    type, out ScoringGiftData data) ||
                    data == null)
                    continue;

                gifts.Add(new AdaptiveGiftSelector.GiftData
                {
                    Type = type,
                    BaseScore = data.BaseScore,
                    BaseWeight = 1f
                });

                maxGiftScore = Mathf.Max(
                    maxGiftScore, data.BaseScore);
            }

            if (gifts.Count == 0)
            {
                Debug.LogError("[STRESS] No gift data.");
                return;
            }

            int total = 0;
            int failed = 0;
            int invalidPath = 0;
            int skippedScenarios = 0;
            int[] highNearA = new int[2];
            int[] highNearOthers = new int[2];
            int[] nearA = new int[2];
            int[] nearOthers = new int[2];

            for (int s = 0; s < scenarios; s++)
            {
                List<Vector3> positions = new();
                List<AdaptiveGiftSelector.PlayerData> players = new();

                bool validScenario = true;

                for (int p = 0; p < 4; p++)
                {
                    if (playerAreas[p] == null)
                    {
                        validScenario = false;
                        break;
                    }

                    Vector3 offset = new Vector3(
                        Random.Range(-randomPositionRadius,
                                     randomPositionRadius),
                        0f,
                        Random.Range(-randomPositionRadius,
                                     randomPositionRadius)
                    );

                    Vector3 raw = playerAreas[p].position + offset;

                    // Ensure the simulated player is on the NavMesh.
                    if (!UnityEngine.AI.NavMesh.SamplePosition(
                        raw,
                        out UnityEngine.AI.NavMeshHit hit,
                        2f,
                        UnityEngine.AI.NavMesh.AllAreas))
                    {
                        validScenario = false;
                        break;
                    }

                    positions.Add(hit.position);

                    // Player 0 always leads; others have varying scores.
                    int score = 100;

                    players.Add(new AdaptiveGiftSelector.PlayerData
                    {
                        ClientId = (ulong)(p + 1001),
                        Position = hit.position,
                        Score = score
                    });
                }

                if (!validScenario)
                {
                    Debug.LogWarning(
                        $"[STRESS] Scenario {s + 1} skipped: " +
                        "Invalid player position on NavMesh."
                    );

                    skippedScenarios++;
                    continue;
                }

                List<Vector3> candidates =
                    sampler.GenerateCandidates(
                        positions,
                        new List<Vector3>());

                if (candidates == null || candidates.Count == 0)
                {
                    Debug.LogWarning(
                        $"[STRESS] Scenario {s + 1} skipped: " +
                        "No valid spawn candidates."
                    );

                    skippedScenarios++;
                    continue;
                }

                for (int mode = 0; mode < 2; mode++)
                {
                    // Mode 0: 4 Player bằng điểm
                    // Mode 1: Player A dẫn điểm

                    for (int p = 0; p < players.Count; p++)
                    {
                        players[p].Score = mode == 0
                            ? 100
                            : (p == 0 ? 200 : 50);
                    }

                    for (int i = 0; i < iterationsPerScenario; i++)
                    {
                        var selected = selector.Select(
                            candidates,
                            players,
                            gifts,
                            sampler,
                            (id, type) => 0f
                        );

                        if (selected == null)
                        {
                            failed++;
                            continue;
                        }

                        total++;

                        float bestDistance = float.PositiveInfinity;
                        int nearestPlayer = -1;

                        for (int p = 0; p < players.Count; p++)
                        {
                            float distance =
                                sampler.CalculatePathDistance(
                                    players[p].Position,
                                    selected.Position);

                            if (distance < bestDistance)
                            {
                                bestDistance = distance;
                                nearestPlayer = p;
                            }
                        }

                        if (nearestPlayer < 0 ||
                            float.IsInfinity(bestDistance) ||
                            float.IsNaN(bestDistance))
                        {
                            invalidPath++;
                            continue;
                        }

                        int baseScore = 0;

                        foreach (var gift in gifts)
                        {
                            if (gift.Type == selected.Type)
                            {
                                baseScore = gift.BaseScore;
                                break;
                            }
                        }

                        bool highValue =
                            (float)baseScore / maxGiftScore >=
                            highValueThreshold;

                        if (nearestPlayer == 0)
                        {
                            nearA[mode]++;

                            if (highValue)
                                highNearA[mode]++;
                        }
                        else
                        {
                            nearOthers[mode]++;

                            if (highValue)
                                highNearOthers[mode]++;
                        }
                    }
                }
            }

            for (int mode = 0; mode < 2; mode++)
            {
                float rateA = nearA[mode] > 0
                    ? 100f * highNearA[mode] / nearA[mode]
                    : 0f;

                float rateOthers = nearOthers[mode] > 0
                    ? 100f * highNearOthers[mode] / nearOthers[mode]
                    : 0f;

                Debug.Log(
                    $"[BALANCE] Mode: {(mode == 0 ? "BASELINE" : "LEADER")}\n" +
                    $"Near A: {nearA[mode]}\n" +
                    $"Near Others: {nearOthers[mode]}\n" +
                    $"High-value near A: {rateA:F2}%\n" +
                    $"High-value near Others: {rateOthers:F2}%"
                );
            }
        }
    }
}
