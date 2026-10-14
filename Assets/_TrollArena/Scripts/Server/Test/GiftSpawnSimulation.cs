
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class GiftSpawnSimulation : MonoBehaviour
{
    [Serializable]
    public class SimGift
    {
        public string giftName;
        public int score;
        public float baseWeight = 1f;
        public bool completesLeaderCombo;
    }

    [Serializable]
    public class SimPlayer
    {
        public Transform position;
        public int score;
    }

    private struct Result
    {
        public int pointIndex;
        public int giftIndex;
    }

    [Header("Simulation")]
    [SerializeField] private int iterations = 10000;
    [SerializeField] private int randomSeed = 12345;

    [Header("Map")]
    [SerializeField] private List<Transform> spawnPoints = new();

    [Header("Players")]
    [SerializeField] private SimPlayer leader;
    [SerializeField] private SimPlayer trailingPlayer;

    [Header("Gifts")]
    [SerializeField] private List<SimGift> giftTypes = new();

    [Header("Parameters")]
    [SerializeField] private float nearDistance = 10f;
    [SerializeField] private int highValueThreshold = 50;
    [SerializeField, Range(0f, 0.9f)]
    private float scorePenalty = 0.7f;
    [SerializeField, Range(0f, 0.9f)]
    private float comboPenalty = 0.6f;

    [ContextMenu("Run 10000 Spawn Simulations")]
    public void RunSimulation()
    {
        if (iterations <= 0 || leader == null ||
            trailingPlayer == null ||
            leader.position == null ||
            trailingPlayer.position == null ||
            spawnPoints.Count == 0 ||
            giftTypes.Count == 0)
        {
            Debug.LogError("Simulation configuration invalid.");
            return;
        }

        foreach (Transform point in spawnPoints)
        {
            if (point == null)
            {
                Debug.LogError("Spawn point is null.");
                return;
            }
        }

        float maxGiftScore = 1f;
        foreach (var gift in giftTypes)
        {
            if (gift == null || gift.baseWeight < 0f)
            {
                Debug.LogError("Invalid gift configuration.");
                return;
            }

            maxGiftScore = Mathf.Max(maxGiftScore, gift.score);
        }

        string folder = Path.Combine(
            Application.persistentDataPath,
            "GiftSimulation"
        );
        Directory.CreateDirectory(folder);

        string detailPath = Path.Combine(folder, "details.csv");
        string summaryPath = Path.Combine(folder, "summary.csv");

        using StreamWriter detail = new StreamWriter(detailPath);
        using StreamWriter summary = new StreamWriter(summaryPath);

        detail.WriteLine(
            "Algorithm,Iteration,Point,Gift,Score," +
            "LeaderDistance,TrailingDistance,HighValue," +
            "NearLeader,NearTrailing,CompletesLeaderCombo"
        );

        summary.WriteLine(
            "Algorithm,Total,HighValueNearLeaderRate," +
            "HighValueNearTrailingRate,LeaderComboRate," +
            "OverallHighValueRate"
        );

        RunAlgorithm(
            false, maxGiftScore, detail, summary
        );

        RunAlgorithm(
            true, maxGiftScore, detail, summary
        );

        Debug.Log("[SIMULATION] Completed!");
        Debug.Log($"[SIMULATION] Details: {detailPath}");
        Debug.Log($"[SIMULATION] Summary: {summaryPath}");
    }

    private void RunAlgorithm(
        bool adaptive,
        float maxGiftScore,
        StreamWriter detail,
        StreamWriter summary)
    {
        // Same seed for reproducibility.
        System.Random rng = new System.Random(randomSeed);

        int highNearLeader = 0;
        int highNearTrailing = 0;
        int comboNearLeader = 0;
        int totalHigh = 0;

        string algorithm = adaptive ? "Adaptive" : "Random";

        for (int i = 0; i < iterations; i++)
        {
            Result result = SelectSpawn(
                adaptive, maxGiftScore, rng
            );

            if (result.pointIndex < 0)
            {
                Debug.LogError("No valid spawn candidates.");
                return;
            }

            Transform point = spawnPoints[result.pointIndex];
            SimGift gift = giftTypes[result.giftIndex];

            float leaderDistance = Vector3.Distance(
                point.position, leader.position.position
            );

            float trailingDistance = Vector3.Distance(
                point.position, trailingPlayer.position.position
            );

            bool high = gift.score >= highValueThreshold;
            bool nearLeader = leaderDistance <= nearDistance;
            bool nearTrailing = trailingDistance <= nearDistance;
            bool combo = gift.completesLeaderCombo;

            if (high) totalHigh++;
            if (high && nearLeader) highNearLeader++;
            if (high && nearTrailing) highNearTrailing++;
            if (combo && nearLeader) comboNearLeader++;

            detail.WriteLine(
                $"{algorithm},{i + 1},{result.pointIndex}," +
                $"{gift.giftName},{gift.score}," +
                $"{leaderDistance:F2},{trailingDistance:F2}," +
                $"{high},{nearLeader},{nearTrailing},{combo}"
            );
        }

        float percent = 100f / iterations;

        summary.WriteLine(
            $"{algorithm},{iterations}," +
            $"{highNearLeader * percent:F2}," +
            $"{highNearTrailing * percent:F2}," +
            $"{comboNearLeader * percent:F2}," +
            $"{totalHigh * percent:F2}"
        );

        Debug.Log(
            $"[{algorithm}] High near leader: " +
            $"{highNearLeader * percent:F2}% | " +
            $"High near trailing: " +
            $"{highNearTrailing * percent:F2}% | " +
            $"Combo near leader: " +
            $"{comboNearLeader * percent:F2}%"
        );
    }

    private Result SelectSpawn(
        bool adaptive,
        float maxGiftScore,
        System.Random rng)
    {
        List<Result> candidates = new();
        List<float> weights = new();
        float totalWeight = 0f;

        float scoreDifference = leader.score - trailingPlayer.score;
        float leadFactor = scoreDifference > 0f ? 1f : 0f;

        for (int p = 0; p < spawnPoints.Count; p++)
        {
            Transform point = spawnPoints[p];

            float leaderDistance = Vector3.Distance(
                point.position, leader.position.position
            );

            float proximity = Mathf.Clamp01(
                1f - leaderDistance / 25f
            );

            for (int g = 0; g < giftTypes.Count; g++)
            {
                SimGift gift = giftTypes[g];

                float weight = Mathf.Max(0f, gift.baseWeight);

                if (adaptive)
                {
                    float giftValue = Mathf.Clamp01(
                        gift.score / maxGiftScore
                    );

                    float scoreFactor =
                        1f - scorePenalty *
                        leadFactor * giftValue * proximity;

                    float comboRisk =
                        gift.completesLeaderCombo ? 1f : 0f;

                    float comboFactor =
                        1f - comboPenalty *
                        comboRisk * proximity;

                    weight *= scoreFactor * comboFactor;
                }

                if (weight <= 0f)
                    continue;

                candidates.Add(new Result
                {
                    pointIndex = p,
                    giftIndex = g
                });

                weights.Add(weight);
                totalWeight += weight;
            }
        }

        if (totalWeight <= 0f)
            return new Result { pointIndex = -1, giftIndex = -1 };

        double roll = rng.NextDouble() * totalWeight;

        for (int i = 0; i < candidates.Count; i++)
        {
            roll -= weights[i];

            if (roll < 0.0)
                return candidates[i];
        }

        return candidates[candidates.Count - 1];
    }
}
