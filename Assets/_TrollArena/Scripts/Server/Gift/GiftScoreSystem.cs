using System.Collections.Generic;
using TrollArena.Server.Room;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.VisualScripting;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class GiftScoreSystem : MonoBehaviour
    {
        [SerializeField] private ScoringGiftCatalog catalog;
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
            if(catalog == null) return false;
            if(depositResult == null) return false;
            if(depositResult.DepositedGifts == null || depositResult.DepositedGifts.Length == 0) return false;
            foreach (DepositedGift gift in depositResult.DepositedGifts) 
            {
                if (gift == null) continue;
                if (!catalog.TryGetGiftData(gift.GiftType, out ScoringGiftData data)) continue;
                if(data == null) continue;
                score += data.BaseScore;
            }
            return score > 0;
        }

        public bool TryAddPlayerScore(
            ulong clientId,
            int depositScore,
            out int totalScore)
        {
            totalScore = 0;
            if(depositScore <= 0) return false;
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
    }
}
