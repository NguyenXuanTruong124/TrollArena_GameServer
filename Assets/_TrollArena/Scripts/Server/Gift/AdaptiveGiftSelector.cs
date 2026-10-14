
using System.Collections.Generic;
using TrollArena.Shared.Gift;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class AdaptiveGiftSelector : MonoBehaviour
    {
        [System.Serializable]
        public class PlayerData
        {
            public ulong ClientId;
            public Vector3 Position;
            public int Score;
        }

        [System.Serializable]
        public class GiftData
        {
            public ScoringGiftType Type;
            public int BaseScore;
            public float BaseWeight = 1f;
        }

        public class Candidate
        {
            public Vector3 Position;
            public ScoringGiftType Type;
            public float Weight;
        }

        [Header("Adaptive Parameters")]
        [SerializeField, Range(0f, 0.9f)]
        private float scorePenalty = 0.7f;

        [SerializeField, Range(0f, 0.9f)]
        private float comboPenalty = 0.6f;

        [SerializeField] private float influenceDistance = 25f;

        public Candidate Select(
            List<Vector3> positions,
            List<PlayerData> players,
            List<GiftData> giftTypes,
            DynamicGiftPositionSampler sampler,
            System.Func<ulong, ScoringGiftType, float> comboRisk)
        {
            if (positions == null || players == null ||
                giftTypes == null || sampler == null ||
                players.Count == 0 || giftTypes.Count == 0)
                return null;

            int minScore = int.MaxValue;
            int maxScore = int.MinValue;
            float maxGiftScore = 1f;

            foreach (PlayerData player in players)
            {
                minScore = Mathf.Min(minScore, player.Score);
                maxScore = Mathf.Max(maxScore, player.Score);
            }

            foreach (GiftData gift in giftTypes)
                maxGiftScore = Mathf.Max(
                    maxGiftScore, gift.BaseScore
                );

            List<Candidate> candidates = new();
            float totalWeight = 0f;

            foreach (Vector3 position in positions)
            {
                float[] distances = new float[players.Count];
                bool reachable = false;

                for (int p = 0; p < players.Count; p++)
                {
                    distances[p] = sampler.CalculatePathDistance(
                        players[p].Position, position
                    );

                    if (!float.IsInfinity(distances[p]))
                        reachable = true;
                }

                if (!reachable)
                    continue;

                foreach (GiftData gift in giftTypes)
                {
                    float weight = Mathf.Max(
                        0f, gift.BaseWeight
                    );

                    if (weight <= 0f)
                        continue;

                    float giftValue = Mathf.Clamp01(
                        gift.BaseScore / maxGiftScore
                    );

                    for (int p = 0; p < players.Count; p++)
                    {
                        if (float.IsInfinity(distances[p]))
                            continue;

                        PlayerData player = players[p];

                        float lead = maxScore == minScore
                            ? 0f
                            : (float)(player.Score - minScore) /
                              (maxScore - minScore);

                        float proximity = Mathf.Clamp01(
                            1f - distances[p] /
                            Mathf.Max(0.01f, influenceDistance)
                        );

                        float scoreFactor =
                            1f - scorePenalty *
                            lead * giftValue * proximity;

                        float risk = comboRisk == null
                            ? 0f
                            : Mathf.Clamp01(
                                comboRisk(player.ClientId, gift.Type)
                            );

                        float comboFactor =
                            1f - comboPenalty *
                            risk * proximity;

                        weight *= Mathf.Max(
                            0.01f,
                            scoreFactor * comboFactor
                        );
                    }

                    if (weight <= 0f)
                        continue;

                    candidates.Add(new Candidate
                    {
                        Position = position,
                        Type = gift.Type,
                        Weight = weight
                    });

                    totalWeight += weight;
                }
            }

            if (totalWeight <= 0f)
                return null;

            float roll = Random.value * totalWeight;

            foreach (Candidate candidate in candidates)
            {
                roll -= candidate.Weight;

                if (roll < 0f)
                    return candidate;
            }

            return candidates[candidates.Count - 1];
        }
    }
}
