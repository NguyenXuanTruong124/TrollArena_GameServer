using System.Collections.Generic;
using TrollArena.Server.Gameplay;
using TrollArena.Server.Gift;
using TrollArena.Server.Room;
using TrollArena.Shared.Player;
using TrollArena.Shared.Result;
using TrollArena.Shared.Room;
using UnityEngine;

namespace TrollArena.Server.Result
{
    public class MatchResultSystem : MonoBehaviour
    {
        [SerializeField] private GiftScoreSystem giftScoreSystem;
        [SerializeField] private ServerMatchManager serverMatchManager;

        public bool TryGetMatchContext(string roomId, out MatchContext context)
        {
            if (serverMatchManager != null)
            {
                return serverMatchManager.TryGetMatch(roomId, out context);
            }
            context = null;
            return false;
        }

        public bool TryBuildMatchResult(GameRoom room, out MatchResultSnapshot matchResultSnapshot)
        {
            matchResultSnapshot = default;
            if (room == null) return false;
            if (room.RoomState != RoomState.ENDED) return false;
            if (giftScoreSystem == null) return false;
            if (serverMatchManager == null || !serverMatchManager.TryGetMatch(room.RoomId, out MatchContext context))
            {
                Debug.LogError(
                    $"[MATCH RESULT] MatchContext not found for room: {room.RoomId}"
                );

                return false;
            }
            List<(ulong clientId, int score)> playerScores = new();

            //foreach (RoomPlayer roomPlayer in room.Players.Values)
            //{
            //    if (roomPlayer == null) continue;

            //    if (!giftScoreSystem.TryGetPlayerScore(
            //        roomPlayer.ClientId,
            //        out int score))
            //    {
            //        score = 0;
            //    }

            //    playerScores.Add((roomPlayer.ClientId, score));
            //}
            foreach (ulong clientId in context.PlayerIds)
            {
                bool found = giftScoreSystem.TryGetPlayerScore(
                    clientId, out int score);

                Debug.Log(
                    $"[RESULT SCORE] ClientId={clientId} | " +
                    $"Score={score} | Found={found}");

                playerScores.Add((clientId, score));
            }
            playerScores.Sort((a, b) =>
            {
                int scoreCompare = b.score.CompareTo(a.score);

                if (scoreCompare != 0)
                {
                    return scoreCompare;
                }

                return a.clientId.CompareTo(b.clientId);
            });

            PlayerMatchResultSnapshot[] playerResults =
                new PlayerMatchResultSnapshot[playerScores.Count];

            //for (int i = 0; i < playerScores.Count; i++)
            //{
            //    playerResults[i] = new PlayerMatchResultSnapshot(
            //        playerScores[i].clientId,
            //        playerScores[i].score,
            //        i + 1
            //    );
            //}
            for (int i = 0; i < playerScores.Count; i++)
            {
                ulong clientId = playerScores[i].clientId;

                context.PlayerIdsByClient.TryGetValue(
                    clientId, out string playerId);

                context.PlayerAvatars.TryGetValue(
                    clientId, out string avatarId);

                context.PlayerTeams.TryGetValue(
                    clientId, out PlayerTeam team);

                playerResults[i] = new PlayerMatchResultSnapshot(
                    clientId,
                    playerScores[i].score,
                    i + 1,
                    playerId,
                    avatarId,
                    team
                );
            }
            if (room.GameMode == GameMode.FFA)
            {
                matchResultSnapshot = new(room.GameMode, playerResults, 0, 0, PlayerTeam.NONE);
            } else if (room.GameMode == GameMode.TEAM_2V2)
            {
                giftScoreSystem.TryGetTeamScore(room, PlayerTeam.TEAM_A, out int teamAScore);
                giftScoreSystem.TryGetTeamScore(room, PlayerTeam.TEAM_B, out int teamBScore);
                PlayerTeam winTeam;
                if (teamAScore > teamBScore)
                {
                    winTeam = PlayerTeam.TEAM_A;
                }
                else if (teamBScore > teamAScore)
                {
                        winTeam = PlayerTeam.TEAM_B;
                } else
                {
                    winTeam = PlayerTeam.NONE;
                }
                matchResultSnapshot = new(room.GameMode, playerResults, teamAScore, teamBScore, winTeam);
                }
            return true;
            }
        }
    }
