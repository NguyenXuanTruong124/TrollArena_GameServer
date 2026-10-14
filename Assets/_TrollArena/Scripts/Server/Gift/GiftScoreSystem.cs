using System;
using System.Collections.Generic;
using TrollArena.Server.Room;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class GiftScoreSystem : MonoBehaviour
    {
        [SerializeField] private ScoringGiftCatalog catalog;

        [Header("Combo Recipes")]
        [SerializeField] private GiftComboRecipe[] comboRecipes;

        [SerializeField] private readonly PlayerSessionManager sessionManager;
        [SerializeField] private RoomManager roomManager;
        private readonly Dictionary<ulong, int> playerScores = new();

        private void OnEnable()
        {
            if (sessionManager != null)
            {
                sessionManager.PlayerSessionRemoved += HandlePlayerSessionRemoved;
            }
            if (roomManager != null)
            {
                roomManager.RoomStateChanged += HandleRoomStateChanged;
            }
        }

        private void OnDisable()
        {
            if (sessionManager != null)
            {
                sessionManager.PlayerSessionRemoved -= HandlePlayerSessionRemoved;
            }
            if(roomManager != null)
            {
                roomManager.RoomStateChanged -= HandleRoomStateChanged;
            }
        }
        public bool TryCalculateDepositScore(
            DepositResult depositResult,
            out int score)
        {
            score = 0;
            if(catalog == null || 
                depositResult == null || 
                depositResult.DepositedGifts == null || 
                depositResult.DepositedGifts.Length == 0) return false;
            long baseScore = 0;
            Dictionary<ScoringGiftType, int> giftCounts = new();
            foreach (DepositedGift gift in depositResult.DepositedGifts) 
            {
                if (gift == null) continue;
                if (!catalog.TryGetGiftData(gift.GiftType, out ScoringGiftData data)) continue;
                if(data == null || data.BaseScore <= 0) continue;
                baseScore += data.BaseScore;
                if (!giftCounts.TryAdd(gift.GiftType, 1)) giftCounts[gift.GiftType]++;
            }
            int comboBonus = CalculateBestComboBonus(giftCounts, out string comboName);

            long finalScore = baseScore + comboBonus;

            if (finalScore > int.MaxValue) return false;

            score = (int)finalScore;

            Debug.Log(
                $"[GIFT COMBO] Base={baseScore} | " +
                $"Combo={comboName} | " +
                $"Bonus={comboBonus} | " +
                $"Final={score}"
            );

            return score > 0;
        }

        private int CalculateBestComboBonus(
    Dictionary<ScoringGiftType, int> giftCounts,
    out string comboName)
        {
            comboName = "None";

            if (comboRecipes == null)
                return 0;

            int bestBonus = 0;

            foreach (GiftComboRecipe recipe in comboRecipes)
            {
                if (recipe == null ||
                    recipe.RequiredGifts == null ||
                    recipe.RequiredGifts.Length == 0)
                {
                    continue;
                }

                if (!MatchesRecipe(giftCounts, recipe.RequiredGifts))
                    continue;

                if (recipe.BonusScore <= bestBonus)
                    continue;

                bestBonus = recipe.BonusScore;
                comboName = recipe.ComboName;
            }

            return bestBonus;
        }

        private bool MatchesRecipe(
            Dictionary<ScoringGiftType, int> availableGifts,
            ScoringGiftType[] requiredGifts)
        {
            Dictionary<ScoringGiftType, int> requiredCounts = new();

            foreach (ScoringGiftType type in requiredGifts)
            {
                if (!requiredCounts.TryAdd(type, 1))
                    requiredCounts[type]++;
            }

            foreach (var requirement in requiredCounts)
            {
                if (!availableGifts.TryGetValue(
                    requirement.Key,
                    out int availableCount))
                {
                    return false;
                }

                if (availableCount < requirement.Value)
                    return false;
            }

            return true;
        }

        public bool CanAddPlayerScore(ulong clientId, int depositScore)
        {
            if (depositScore <= 0) return false;

            playerScores.TryGetValue(clientId, out int currentScore);

            return (long)currentScore + depositScore <= int.MaxValue;
        }

        public bool TryGetDepositPopupData(
    DepositResult result,
    out DepositScorePopupData[] giftScores,
    out DepositComboPopupData combo)
        {
            giftScores = null;
            combo = default;

            if (catalog == null ||
                result?.DepositedGifts == null ||
                result.DepositedGifts.Length == 0)
                return false;

            List<DepositScorePopupData> details = new();
            Dictionary<ScoringGiftType, int> giftCounts = new();

            foreach (DepositedGift gift in result.DepositedGifts)
            {
                if (gift == null ||
                    !catalog.TryGetGiftData(
                        gift.GiftType,
                        out ScoringGiftData data) ||
                    data == null ||
                    data.BaseScore <= 0)
                    return false;

                details.Add(new DepositScorePopupData
                {
                    GiftType = gift.GiftType,
                    Score = data.BaseScore
                });

                if (!giftCounts.TryAdd(gift.GiftType, 1))
                    giftCounts[gift.GiftType]++;
            }

            int bonus = CalculateBestComboBonus(
                giftCounts,
                out string comboName
            );

            giftScores = details.ToArray();

            combo = new DepositComboPopupData
            {
                HasCombo = bonus > 0,
                BonusScore = bonus,
                ComboName = comboName
            };

            return true;
        }

        public bool TryAddPlayerScore(
            ulong clientId,
            int depositScore,
            out int totalScore)
        {
            totalScore = 0;
            if (!CanAddPlayerScore(clientId, depositScore))
                return false;
            if (depositScore <= 0) return false;
            if (!playerScores.ContainsKey(clientId))
            {
                if(!playerScores.TryAdd(clientId, depositScore)) return false;
                totalScore = depositScore;
                return true;
            } 
            if (!playerScores.TryGetValue(clientId, out totalScore))
            {
                return false;
            }
            totalScore += depositScore;
            playerScores[clientId] = totalScore;
            return true;
        }

        public bool TryGetPlayerScore(
            ulong clientId, 
            out int totalScore)
        {
            totalScore = 0;
            if(!playerScores.ContainsKey(clientId)) return false;
            if(!playerScores.TryGetValue(clientId, out totalScore)) return false;
            return true;
        }

        public bool RemovePlayerScore(
            ulong clientId)
        { 
            return playerScores.Remove(clientId);
        }

        private void HandlePlayerSessionRemoved(ulong clientId) 
        { 
            RemovePlayerScore(clientId);
        }

        private void HandleRoomStateChanged(GameRoom room)
        {
            if (room == null) return;
            if(room.RoomState != RoomState.ENDED) return;
            foreach(RoomPlayer roomPlayer in room.Players.Values)
            {
                if(roomPlayer == null) continue;
                RemovePlayerScore(roomPlayer.ClientId);
            }
        }

        public bool TryGetTeamScore(
            GameRoom room,
            PlayerTeam team,
            out int teamScore)
        {
            teamScore = 0;
            if(room == null) return false;
            if(team == PlayerTeam.NONE) return false;
            foreach(RoomPlayer player in room.Players.Values)
            {
                if(player == null) continue;
                if (player.PlayerTeam != team) continue;
                if(!TryGetPlayerScore(player.ClientId, out int playerScore)) return false;
                teamScore += playerScore;
            }
            return true;
        }

        public float GetComboCompletionRisk(
            ulong clientId,
            ScoringGiftType candidateType,
            PlayerCarrySystem carrySystem)
        {
            if (carrySystem == null || comboRecipes == null) return 0f;

            if (!carrySystem.TryGetCarryState(clientId, out var carry) || carry == null) return 0f;

            Dictionary<ScoringGiftType, int> owned = new();

            foreach (CarriedGift gift in carry.Gifts)
            {
                if (gift == null) continue;

                if (!owned.TryAdd(gift.GiftType, 1)) owned[gift.GiftType]++;
            }

            float highestRisk = 0f;

            foreach (GiftComboRecipe recipe in comboRecipes)
            {
                if (recipe?.RequiredGifts == null || recipe.RequiredGifts.Length == 0 || recipe.BonusScore <= 0) continue;

                Dictionary<ScoringGiftType, int> required = new();

                foreach (var type in recipe.RequiredGifts)
                {
                    if (!required.TryAdd(type, 1)) required[type]++;
                }

                int matchedBefore = 0;
                int matchedAfter = 0;

                foreach (var pair in required)
                {
                    owned.TryGetValue(pair.Key, out int count);

                    matchedBefore += Mathf.Min(count, pair.Value);

                    if (pair.Key == candidateType) count++;

                    matchedAfter += Mathf.Min(count, pair.Value);
                }

                int total = recipe.RequiredGifts.Length;

                if (matchedAfter <= matchedBefore) continue;

                float risk = matchedAfter == total ? 1f : 0.5f * matchedAfter / total;

                highestRisk = Mathf.Max(highestRisk, risk);
            }

            return highestRisk;
        }
    }
}
