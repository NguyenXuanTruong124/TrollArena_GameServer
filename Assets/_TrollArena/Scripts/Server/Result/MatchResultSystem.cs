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

                // Hòa điểm (> 0): người đạt được mức điểm đó trước sẽ xếp hạng cao hơn
                if (a.score > 0)
                {
                    long orderA = giftScoreSystem.TryGetPlayerLastScoreOrder(a.clientId, out long oa) ? oa : long.MaxValue;
                    long orderB = giftScoreSystem.TryGetPlayerLastScoreOrder(b.clientId, out long ob) ? ob : long.MaxValue;
                    int orderCompare = orderA.CompareTo(orderB);
                    if (orderCompare != 0)
                    {
                        return orderCompare;
                    }
                }

                return a.clientId.CompareTo(b.clientId);
            });

            int teamAScore = 0;
            int teamBScore = 0;
            PlayerTeam winTeam = PlayerTeam.NONE;

            if (room.GameMode == GameMode.TEAM_2V2)
            {
                List<ulong> teamAMembers = new();
                List<ulong> teamBMembers = new();
                long sumA = 0;
                long sumB = 0;

                foreach (var entry in playerScores)
                {
                    PlayerTeam memberTeam = PlayerTeam.NONE;
                    if (context != null)
                    {
                        context.PlayerTeams.TryGetValue(entry.clientId, out memberTeam);
                    }
                    if (memberTeam == PlayerTeam.NONE && room.Players != null && room.Players.TryGetValue(entry.clientId, out RoomPlayer rp))
                    {
                        memberTeam = rp.PlayerTeam;
                    }

                    if (memberTeam == PlayerTeam.TEAM_A)
                    {
                        teamAMembers.Add(entry.clientId);
                        sumA += entry.score;
                    }
                    else if (memberTeam == PlayerTeam.TEAM_B)
                    {
                        teamBMembers.Add(entry.clientId);
                        sumB += entry.score;
                    }
                }

                teamAScore = (int)System.Math.Min(sumA, int.MaxValue);
                teamBScore = (int)System.Math.Min(sumB, int.MaxValue);

                if (teamAScore > teamBScore)
                {
                    winTeam = PlayerTeam.TEAM_A;
                }
                else if (teamBScore > teamAScore)
                {
                    winTeam = PlayerTeam.TEAM_B;
                }
                else if (teamAScore > 0)
                {
                    // Hòa điểm (> 0): đội nào đạt được mức điểm đó trước sẽ thắng (#1)
                    long teamAOrder = giftScoreSystem.TryGetTeamLastScoreOrder(teamAMembers, out long oa) ? oa : long.MaxValue;
                    long teamBOrder = giftScoreSystem.TryGetTeamLastScoreOrder(teamBMembers, out long ob) ? ob : long.MaxValue;

                    if (teamAOrder < teamBOrder)
                    {
                        winTeam = PlayerTeam.TEAM_A;
                    }
                    else if (teamBOrder < teamAOrder)
                    {
                        winTeam = PlayerTeam.TEAM_B;
                    }
                    else
                    {
                        winTeam = PlayerTeam.NONE;
                    }
                }
                else
                {
                    // Hòa 0 - 0: không ai ghi điểm -> giữ Hòa (cả 2 đội xếp #2)
                    winTeam = PlayerTeam.NONE;
                }
            }

            List<(ulong clientId, int score, int rank, string playerId, string avatarId, PlayerTeam team)> resolvedEntries = new();

            for (int i = 0; i < playerScores.Count; i++)
            {
                ulong clientId = playerScores[i].clientId;
                int individualScore = playerScores[i].score;

                string playerId = "";
                string avatarId = "avatar_01";
                PlayerTeam team = PlayerTeam.NONE;

                if (context != null)
                {
                    context.PlayerIdsByClient.TryGetValue(clientId, out playerId);
                    context.PlayerAvatars.TryGetValue(clientId, out avatarId);
                    context.PlayerTeams.TryGetValue(clientId, out team);
                }

                if (string.IsNullOrEmpty(playerId) && room.Players != null)
                {
                    if (room.Players.TryGetValue(clientId, out RoomPlayer rp))
                    {
                        playerId = rp.PlayerId;
                        avatarId = rp.AvatarId;
                        team = rp.PlayerTeam;
                    }
                    else
                    {
                        foreach (var p in room.Players.Values)
                        {
                            if (p.ClientId == clientId)
                            {
                                playerId = p.PlayerId;
                                avatarId = p.AvatarId;
                                team = p.PlayerTeam;
                                break;
                            }
                        }
                    }
                }

                // Bảo vệ không bao giờ bị null để tránh lỗi serialization mạng
                if (string.IsNullOrEmpty(playerId)) playerId = "Player";
                if (string.IsNullOrEmpty(avatarId)) avatarId = "avatar_01";

                int assignedRank;
                if (room.GameMode == GameMode.TEAM_2V2)
                {
                    // Đội thắng xếp #1, đội thua (hoặc hòa) đều xếp #2
                    assignedRank = (winTeam != PlayerTeam.NONE && team == winTeam) ? 1 : 2;
                }
                else
                {
                    assignedRank = i + 1;
                }

                resolvedEntries.Add((clientId, individualScore, assignedRank, playerId, avatarId, team));
            }

            if (room.GameMode == GameMode.TEAM_2V2)
            {
                // Xếp đội thắng (#1) lên trên, đội thua (#2) xuống dưới; luôn gom 2 người cùng team đứng liền nhau
                resolvedEntries.Sort((a, b) =>
                {
                    int rankCompare = a.rank.CompareTo(b.rank);
                    if (rankCompare != 0) return rankCompare;

                    int teamCompare = ((int)a.team).CompareTo((int)b.team);
                    if (teamCompare != 0) return teamCompare;

                    int scoreCompare = b.score.CompareTo(a.score);
                    if (scoreCompare != 0) return scoreCompare;

                    return a.clientId.CompareTo(b.clientId);
                });
            }

            PlayerMatchResultSnapshot[] playerResults =
                new PlayerMatchResultSnapshot[resolvedEntries.Count];

            for (int i = 0; i < resolvedEntries.Count; i++)
            {
                var e = resolvedEntries[i];
                playerResults[i] = new PlayerMatchResultSnapshot(
                    e.clientId,
                    e.score,
                    e.rank,
                    e.playerId,
                    e.avatarId,
                    e.team
                );
            }

            if (room.GameMode == GameMode.FFA)
            {
                matchResultSnapshot = new(room.GameMode, playerResults, 0, 0, PlayerTeam.NONE);
            }
            else if (room.GameMode == GameMode.TEAM_2V2)
            {
                matchResultSnapshot = new(room.GameMode, playerResults, teamAScore, teamBScore, winTeam);
            }
            return true;
            }
        }
    }
