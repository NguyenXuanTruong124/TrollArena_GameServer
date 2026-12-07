using System;
using System.Collections.Generic;
using TrollArena.Server.Room;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class GiftScoreSystem : MonoBehaviour
    {
        [SerializeField] private ScoringGiftCatalog catalog;

        [SerializeField] private PlayerSessionManager sessionManager;
        [SerializeField] private RoomManager roomManager;

        [Header("Time Combo")]
        [SerializeField, Min(0.1f)] private float comboWindow = 5f;

        [Header("Special Gift")]
        [Tooltip("Select the Special Gift type from ScoringGiftType.")]
        [SerializeField] private ScoringGiftType specialGiftType;

        private readonly Dictionary<ulong, int> playerScores = new();
        private readonly Dictionary<ulong, long> playerLastScoreOrders = new();
        private readonly Dictionary<ulong, ComboState> comboStates = new();
        private long scoreOrderSequence = 0;
        public sealed class DepositScoreCommit
        {
            public bool IsCommitted { get; internal set; }
        }
        private class ComboState
        {
            public int Count;
            public double LastDepositTime;
        }
        public void GetReconnectCombo(ulong clientId, out int count, out double lastDeposit, out float window)
        {
            count = comboStates.TryGetValue(clientId, out ComboState combo) ? combo.Count : 0;
            lastDeposit = combo != null ? combo.LastDepositTime : 0;
            window = comboWindow;
        }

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
        private bool TryGetServerTime(out double time)
        {
            time = 0;

            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return false;

            time = NetworkManager.Singleton.ServerTime.Time;
            return true;
        }
        private bool TryGetNextCombo(
            ulong clientId,
            out int nextCombo)
        {
            nextCombo = 1;

            if (!TryGetServerTime(out double now)) return false;

            if (!comboStates.TryGetValue(clientId, out ComboState state)) return true;

            double elapsed = now - state.LastDepositTime;

            if (elapsed >= 0 && elapsed <= comboWindow)
            {
                if (state.Count == int.MaxValue) return false;

                nextCombo = state.Count + 1;
            }

            return true;
        }
        private bool TryGetSingleGiftData(
            DepositResult result,
            out DepositedGift gift,
            out ScoringGiftData data)
        {
            gift = null;
            data = null;

            if (catalog == null || result?.DepositedGifts == null || result.DepositedGifts.Length != 1) return false;

            gift = result.DepositedGifts[0];

            if (gift == null) return false;

            if (!catalog.TryGetGiftData(gift.GiftType, out data)) return false;

            return data != null && data.BaseScore > 0;
        }
        public bool TryCalculateDepositScore(
            DepositResult depositResult,
            out int score)
        {
            score = 0;
            if (!TryGetSingleGiftData(depositResult, out DepositedGift gift, out ScoringGiftData data)) return false;

            if (!TryGetNextCombo(depositResult.ClientId, out int combo)) return false;

            bool isSpecial = gift.GiftType == specialGiftType;

            long calculatedScore = isSpecial ? data.BaseScore : (long)data.BaseScore * combo;

            if (calculatedScore <= 0 || calculatedScore > int.MaxValue) return false;

            score = (int)calculatedScore;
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

            if (!TryGetSingleGiftData(result, out DepositedGift gift, out ScoringGiftData data)) return false;

            if (!TryGetNextCombo(result.ClientId, out int comboCount)) return false;

            bool isSpecial = gift.GiftType == specialGiftType;

            long bonus = isSpecial ? 0 : (long)data.BaseScore * (comboCount - 1);

            if (bonus > int.MaxValue) return false;

            giftScores = new[]
            {
                new DepositScorePopupData
                {
                    GiftType = gift.GiftType,
                    Score = data.BaseScore
                }
            };
            combo = new DepositComboPopupData
            {
                HasCombo = comboCount > 1,
                ComboName = $"x{comboCount}",
                BonusScore = (int)bonus
            };
            return true;
        }

        public bool TryAddPlayerScore(
            ulong clientId,
            int depositScore,
            out int totalScore)
        {
            return TryAddPlayerScore(clientId, depositScore, out totalScore, null);
        }

        public bool TryAddPlayerScore(ulong clientId, int depositScore, out int totalScore,
            DepositScoreCommit commit)
        {
            totalScore = 0;
            if (commit != null && commit.IsCommitted) return false;
            if (!CanAddPlayerScore(clientId, depositScore)) return false;
            if (!TryGetServerTime(out double now)) return false;
            if (!TryGetNextCombo(clientId, out int nextCombo)) return false;
            playerScores.TryGetValue(clientId, out int currentScore);
            totalScore = currentScore + depositScore;
            // Prepare combo state before the score write. No external callbacks in this boundary.
            bool hadCombo = comboStates.TryGetValue(clientId, out ComboState previousCombo);
            ComboState nextState = new ComboState { Count = nextCombo, LastDepositTime = now };
            comboStates[clientId] = nextState;
            try
            {
                playerScores[clientId] = totalScore;
                playerLastScoreOrders[clientId] = ++scoreOrderSequence;
                if (commit != null) commit.IsCommitted = true;
            }
            catch
            {
                if (hadCombo) comboStates[clientId] = previousCombo;
                else comboStates.Remove(clientId);
                throw;
            }
            return true;
        }

        public bool TryGetPlayerScore(
            ulong clientId,
            out int totalScore)
        {
            return playerScores.TryGetValue(
                clientId, out totalScore);
        }

        public bool TryGetPlayerLastScoreOrder(
            ulong clientId,
            out long lastScoreOrder)
        {
            return playerLastScoreOrders.TryGetValue(
                clientId, out lastScoreOrder);
        }

        public bool TryGetTeamLastScoreOrder(
            IEnumerable<ulong> teamMemberClientIds,
            out long teamLastScoreOrder)
        {
            teamLastScoreOrder = long.MaxValue;
            if (teamMemberClientIds == null) return false;

            bool foundAny = false;
            long maxOrder = 0;

            foreach (ulong clientId in teamMemberClientIds)
            {
                if (playerLastScoreOrders.TryGetValue(clientId, out long order))
                {
                    if (!foundAny || order > maxOrder)
                    {
                        maxOrder = order;
                        foundAny = true;
                    }
                }
            }

            if (foundAny)
            {
                teamLastScoreOrder = maxOrder;
            }
            return foundAny;
        }

        public bool RemovePlayerScore(ulong clientId)
        {
            comboStates.Remove(clientId);
            playerLastScoreOrders.Remove(clientId);
            return playerScores.Remove(clientId);
        }

        public bool TransferPlayerScore(ulong oldClientId, ulong newClientId, out int transferredScore)
        {
            transferredScore = 0;
            if (!CanTransferPlayerScore(oldClientId, newClientId)) return false;
            if (oldClientId == newClientId)
            {
                playerScores.TryGetValue(newClientId, out transferredScore);
                return true;
            }

            if (playerScores.TryGetValue(oldClientId, out int score))
            {
                playerScores.Remove(oldClientId);
                playerScores[newClientId] = score;
                transferredScore = score;
                Debug.Log($"[SCORE] Transferred score={score} from ClientId={oldClientId} to ClientId={newClientId}");
            }
            else
            {
                playerScores.TryGetValue(newClientId, out transferredScore);
            }

            if (playerLastScoreOrders.TryGetValue(oldClientId, out long lastOrder))
            {
                playerLastScoreOrders.Remove(oldClientId);
                playerLastScoreOrders[newClientId] = lastOrder;
            }

            if (comboStates.TryGetValue(oldClientId, out ComboState combo))
            {
                comboStates.Remove(oldClientId);
                comboStates[newClientId] = combo;
            }

            return true;
        }
        public bool CanTransferPlayerScore(ulong from, ulong to) => from == to ||
            (!playerScores.ContainsKey(to) && !comboStates.ContainsKey(to) &&
         !playerLastScoreOrders.ContainsKey(to));

        private void HandlePlayerSessionRemoved(ulong clientId)
        {
            //RemovePlayerScore(clientId);
            comboStates.Remove(clientId);
        }

        private void HandleRoomStateChanged(GameRoom room)
        {
            //if (room == null || room.RoomState != RoomState.ENDED) return;
            //foreach(RoomPlayer roomPlayer in room.Players.Values)
            //{
            //    if(roomPlayer == null) continue;
            //    RemovePlayerScore(roomPlayer.ClientId);
            //}
        }

        public bool TryGetTeamScore(
            GameRoom room,
            PlayerTeam team,
            out int teamScore)
        {
            teamScore = 0;
            if(room == null || team == PlayerTeam.NONE) return false;
            long total = 0;
            foreach (RoomPlayer player in room.Players.Values)
            {
                if(player == null || player.PlayerTeam != team) continue;
                playerScores.TryGetValue(player.ClientId, out int playerScore);
                //if(!TryGetPlayerScore(player.ClientId, out int playerScore)) return false;
                total += playerScore;

                if (total > int.MaxValue) return false;
            }
            teamScore = (int)total;
            return true;
        }

        public float GetComboCompletionRisk(
            ulong clientId,
            ScoringGiftType candidateType,
            PlayerCarrySystem carrySystem)
        {
            return 0f;
        }

        public void ClearMatchScores(IEnumerable<ulong> clientIds)
        {
            if (clientIds == null)
                return;

            foreach (ulong clientId in clientIds)
            {
                RemovePlayerScore(clientId);
            }
        }
    }
}
