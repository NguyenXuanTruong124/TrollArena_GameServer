using System.Collections;
using System.Collections.Generic;
using TrollArena.Server.Gameplay;
using TrollArena.Server.Room;
using TrollArena.Shared.Player;
using TrollArena.Shared.Result;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Networking;

namespace TrollArena.Server.Result
{
    [System.Serializable]
    public class ServerRecordPlayerResultDto
    {
        public string userId;
        public string team;
        public int score;
        public int rank;
        public int rewardCoins;
    }

    [System.Serializable]
    public class ServerRecordCompletedMatchDto
    {
        public string sessionId;
        public string roomId;
        public string gameMode;
        public int mapId;
        public string startTime;
        public string endTime;
        public int durationSeconds;
        public List<ServerRecordPlayerResultDto> playerResults;
    }

    public class MatchResultNetworkHandler : MonoBehaviour
    {
        [SerializeField] private RoomManager roomManager;
        [SerializeField] private MatchResultSystem matchResultSystem;
        private MatchResultNetworkBridge bridge;
        private readonly HashSet<string> finalizedMatchSessions = new();
        private readonly HashSet<string> submittedMatchSessions = new();
        private readonly Dictionary<string, string> pendingResultPayloads = new();
        private readonly Dictionary<string, string> pendingResultRooms = new();
        public IReadOnlyDictionary<string, string> PendingResultPayloads => pendingResultPayloads;
        public bool HasPendingResultsForRoom(string roomId)
        {
            foreach (string pendingRoom in pendingResultRooms.Values) if (pendingRoom == roomId) return true;
            return false;
        }
        private string backendUrl = "https://api-capstone-mini.kaelvercula.me";
        private string serverToken = "trollarena_secure_cleanup_token_2026";

        public void ConfigureBackend(string url, string token)
        {
            if (!string.IsNullOrWhiteSpace(url)) backendUrl = url.TrimEnd('/');
            if (!string.IsNullOrWhiteSpace(token)) serverToken = token;
        }

        private void OnEnable()
        {
            if (roomManager != null)
            {
                roomManager.RoomStateChanged += OnRoomStateChanged;
            }
        }

        private void OnDisable()
        {
            if (roomManager != null)
            {
                roomManager.RoomStateChanged -= OnRoomStateChanged;
            }
        }

        public void OnRoomStateChanged(GameRoom room)
        {
            if (room == null) return;
            if (room.RoomState != RoomState.ENDED) return;
            if (finalizedMatchSessions.Contains(room.MatchSessionId)) return;

            if (matchResultSystem == null)
            {
                matchResultSystem = FindFirstObjectByType<MatchResultSystem>();
            }

            if (matchResultSystem == null)
            {
                Debug.LogError("[MATCH RESULT] MatchResultSystem is null.");
                return;
            }

            if (bridge == null)
            {
                bridge = FindFirstObjectByType<MatchResultNetworkBridge>();
            }

            if (!matchResultSystem.TryBuildMatchResult(
                room,
                out MatchResultSnapshot snapshot))
            {
                Debug.LogError("[MATCH RESULT] Failed to build match result.");
                return;
            }

            if (!finalizedMatchSessions.Add(room.MatchSessionId)) return;
            // Capture the immutable backend payload before any network delivery or room cleanup callback.
            StartCoroutine(SendMatchResultToBackendRoutine(room, snapshot));
            List<ulong> clientIds = room.GetConnectedClientIds();

            if (clientIds.Count > 0 && bridge != null && bridge.IsSpawned)
            {
                // 1. Đồng bộ kết quả qua RPC cho tất cả client còn lại trong phòng để hiển thị UI
                bridge.SyncMatchResultRpc(
                    snapshot,
                    bridge.RpcTarget.Group(
                        clientIds,
                        RpcTargetUse.Temp
                    )
                );
            }

            // 2. SERVER AUTHORITATIVE: Luôn gửi kết quả đầy đủ lên Backend (kể cả khi các player đã out)
        }

        private IEnumerator SendMatchResultToBackendRoutine(GameRoom room, MatchResultSnapshot snapshot)
        {
            if (room == null || snapshot.PlayerMatchResultSnapshots == null || snapshot.PlayerMatchResultSnapshots.Length == 0)
            {
                yield break;
            }

            string url = backendUrl != null ? $"{backendUrl.TrimEnd('/')}/api/matches/record" : null;
            string sessionId = !string.IsNullOrEmpty(room.MatchSessionId) ? room.MatchSessionId : System.Guid.NewGuid().ToString();

            System.DateTime startUtc = room.MatchStartUtc != default ? room.MatchStartUtc : System.DateTime.UtcNow.AddMinutes(-1);
            System.DateTime endUtc = room.MatchEndUtc != default ? room.MatchEndUtc : System.DateTime.UtcNow;

            // Tính số giây thực tế và làm tròn (RoundToInt) thay vì chặt cụt
            int matchDurationSeconds = Mathf.RoundToInt((float)(endUtc - startUtc).TotalSeconds);

            // Nếu trận đấu chạy hết giờ tự nhiên (chênh lệch dưới 2s so với cấu hình phòng) thì chốt đúng cấu hình
            if (room.MatchDuration > 0 && Mathf.Abs(matchDurationSeconds - (int)room.MatchDuration) <= 2)
            {
                matchDurationSeconds = (int)room.MatchDuration;
            }

            matchDurationSeconds = Mathf.Max(1, matchDurationSeconds);
            // Chuẩn hóa endUtc thành mốc giây tròn để Client không bị lệch do sai số mili-giây
            endUtc = startUtc.AddSeconds(matchDurationSeconds);

            var dto = new ServerRecordCompletedMatchDto
            {
                sessionId = sessionId,
                roomId = room.RoomId,
                gameMode = room.GameMode == GameMode.TEAM_2V2 ? "2V2" : "FFA",
                mapId = (int)room.SelectedMapId,
                startTime = startUtc.ToString("o"),
                endTime = endUtc.ToString("o"),
                durationSeconds = matchDurationSeconds,
                playerResults = new List<ServerRecordPlayerResultDto>()
            };

            matchResultSystem.TryGetMatchContext(room.RoomId, out MatchContext matchContext);

            foreach (var p in snapshot.PlayerMatchResultSnapshots)
            {
                // Kiểm tra xem người chơi này có còn ở lại trong phòng lúc hết trận không
                bool isStillInRoom = room.Players.ContainsKey(p.ClientId);

                string playerIdentifier = "";
                if (room.Players.TryGetValue(p.ClientId, out RoomPlayer rp))
                {
                    playerIdentifier = !string.IsNullOrEmpty(rp.UserId) ? rp.UserId : rp.PlayerId;
                }
                else if (matchContext != null && matchContext.UserIdsByClient.TryGetValue(p.ClientId, out string savedUserId))
                {
                    playerIdentifier = savedUserId;
                }
                else if (!string.IsNullOrEmpty(p.PlayerId))
                {
                    playerIdentifier = p.PlayerId;
                }

                if (string.IsNullOrEmpty(playerIdentifier))
                {
                    playerIdentifier = $"Player_{p.ClientId}";
                }

                // Nếu người chơi out ngang (không còn trong phòng) -> Thưởng 0 coin!
                // Nếu người chơi ở lại đến hết trận -> rewardCoins = -1 (để Backend tự động tính thưởng theo Rank / Mode)
                int playerRewardCoins = isStillInRoom ? -1 : 0;

                string teamName = "none";
                int recordedScore = p.Score;

                if (room.GameMode == GameMode.TEAM_2V2)
                {
                    if (p.PlayerTeam == PlayerTeam.TEAM_A)
                    {
                        teamName = "red";
                        recordedScore = snapshot.TeamAScore;
                    }
                    else if (p.PlayerTeam == PlayerTeam.TEAM_B)
                    {
                        teamName = "blue";
                        recordedScore = snapshot.TeamBScore;
                    }
                }

                dto.playerResults.Add(new ServerRecordPlayerResultDto
                {
                    userId = playerIdentifier,
                    score = recordedScore,
                    rank = p.Rank,
                    team = teamName,
                    rewardCoins = playerRewardCoins
                });
            }

            string json = JsonUtility.ToJson(dto);
            room.ResultsCaptured = true;
            pendingResultPayloads[sessionId] = json;
            pendingResultRooms[sessionId] = room.RoomId;
            if (url == null) { Debug.LogError("[BACKEND] BackendConfigurationInvalid; finalized result retained."); yield break; }
            using var request = new UnityWebRequest(url, "POST");
            byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(json);
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("x-server-token", serverToken);
            request.timeout = 10;

            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                submittedMatchSessions.Add(sessionId);
                pendingResultPayloads.Remove(sessionId);
                pendingResultRooms.Remove(sessionId);
                Debug.Log($"[MATCH RESULT SERVER] 🏆 Game Server saved the match (MapId: {dto.mapId}) and awarded rewards. MatchSession: {sessionId}");
            }
            else
            {
                Debug.LogError($"[MATCH RESULT SERVER] ❌ Game Server failed to submit results to the Backend: {request.error} | Response: {request.downloadHandler?.text}");
            }
            if (room.MatchSessionId == sessionId)
                room.ResultSubmissionFinished = submittedMatchSessions.Contains(sessionId);
            if (!submittedMatchSessions.Contains(sessionId))
                Debug.LogError($"[MATCH RESULT] Submission unconfirmed; finalized payload retained. No automatic POST retry without backend idempotency contract. Session={sessionId}");
        }

        public void SetNetworkBridge(MatchResultNetworkBridge runtimeBridge)
        {
            bridge = runtimeBridge;

            Debug.Log(
                $"[MATCH RESULT] Runtime bridge assigned | " +
                $"Name={bridge.gameObject.name} | " +
                $"InstanceId={bridge.GetInstanceID()} | " +
                $"IsSpawned={bridge.IsSpawned}"
            );
        }
    }
}
