using System;
using System.Collections.Generic;
using TrollArena.Server.Gift;
using TrollArena.Server.Room;
using TrollArena.Server.Spawn;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Gameplay
{
    public class ServerMatchManager : MonoBehaviour
    {
        [SerializeField] private RoomManager roomManager;
        [SerializeField] private GiftScoreSystem giftScoreSystem;
        [SerializeField] private ServerMapController serverMapController;
        [SerializeField] private ServerHotspotController hotspotController;
        public event Action<GameRoom> MatchReady;

        private readonly Dictionary<string, MatchContext> matches = new();

        public bool TryGetMatch(
            string roomId,
            out MatchContext context)
        {
            return matches.TryGetValue(roomId, out context);
        }

        private void OnEnable()
        {
            if (roomManager == null)
            {
                Debug.LogError("[MATCH] RoomManager missing.");
                return;
            }

            roomManager.RoomStateChanged += HandleRoomStateChanged;
            roomManager.RoomRemoved += HandleRoomRemoved;
        }

        private void OnDisable()
        {
            if (roomManager != null)
            {
                roomManager.RoomStateChanged -= HandleRoomStateChanged;
                roomManager.RoomRemoved -= HandleRoomRemoved;
            }

            matches.Clear();
        }

        private void HandleRoomStateChanged(GameRoom room)
        {
            if (room == null ||
                NetworkManager.Singleton == null ||
                !NetworkManager.Singleton.IsServer)
            {
                return;
            }

            switch (room.RoomState)
            {
                case RoomState.IN_MATCH:
                    StartMatch(room);
                    break;

                case RoomState.ENDED:
                    //EndMatch(room.RoomId);
                    break;

                case RoomState.LOBBY:
                    EndMatch(room.RoomId);
                    break;
            }
        }

        private void HandleRoomRemoved(GameRoom room)
        {
            if (room != null)
                EndMatch(room.RoomId);
        }

        private void StartMatch(GameRoom room)
        {
            if (matches.ContainsKey(room.RoomId))
            {
                return;
            }
            if (serverMapController == null)
            {
                return;
            }
            if (!serverMapController.ActivateMap(room.SelectedMapId))
            {
                return;
            }

            MatchContext context = new MatchContext(room);

            matches.Add(room.RoomId, context);
            if (hotspotController != null)
            {
                if (!hotspotController.InitializeMatch(room))
                {
                    Debug.LogWarning(
                        $"[MATCH] Hotspot initialization failed. " +
                        $"Room={room.RoomId}"
                    );
                }
            }
            else
            {
                Debug.LogWarning("[MATCH] HotspotController missing.");
            }
            MatchReady?.Invoke(room);

            Debug.Log(
    $"[MATCH START] Room={room.RoomId} | " +
    $"Map={room.SelectedMapId} | " +
    $"Players={context.PlayerIds.Count} | " +
    $"Active Matches={matches.Count}"
);
        }

        private void EndMatch(string roomId)
        {
            if (!matches.TryGetValue(roomId, out MatchContext context))
            {
                Debug.LogWarning(
            $"[MATCH CLEANUP] No context found: {roomId}");
                return;
            }

            if (giftScoreSystem != null)
            {
                giftScoreSystem.ClearMatchScores(context.PlayerIds);
            }
            else
            {
                Debug.LogError("[MATCH CLEANUP] GiftScoreSystem missing.");
            }
            matches.Remove(roomId);

            Debug.Log($"[MATCH CLEANUP] Completed Room={roomId}");
        }

        public bool TryGetMatchByClient(
            ulong clientId,
            out MatchContext context)
        {
            context = null;

            if (roomManager == null ||
                !roomManager.TryGetRoomByClientId(clientId, out GameRoom room))
            {
                return false;
            }

            return matches.TryGetValue(room.RoomId, out context);
        }

        public void UpdatePlayerClientId(string roomId, ulong oldClientId, ulong newClientId, RoomPlayer roomPlayer = null)
        {
            if (oldClientId == newClientId) return;
            if (string.IsNullOrEmpty(roomId) || !matches.TryGetValue(roomId, out MatchContext context))
                return;

            if (context.PlayerIds.Contains(oldClientId))
            {
                context.PlayerIds.Remove(oldClientId);
            }
            if (!context.PlayerIds.Contains(newClientId))
            {
                context.PlayerIds.Add(newClientId);
            }

            string playerId = roomPlayer != null ? roomPlayer.PlayerId : "Player";
            string userId = roomPlayer != null && !string.IsNullOrEmpty(roomPlayer.UserId) ? roomPlayer.UserId : playerId;
            string avatarId = roomPlayer != null ? roomPlayer.AvatarId : "avatar_01";
            PlayerTeam team = roomPlayer != null ? roomPlayer.PlayerTeam : PlayerTeam.NONE;

            if (context.PlayerIdsByClient.TryGetValue(oldClientId, out string savedPlayerId))
            {
                playerId = savedPlayerId;
                context.PlayerIdsByClient.Remove(oldClientId);
            }
            context.PlayerIdsByClient[newClientId] = playerId;

            if (context.UserIdsByClient.TryGetValue(oldClientId, out string savedUserId))
            {
                userId = savedUserId;
                context.UserIdsByClient.Remove(oldClientId);
            }
            context.UserIdsByClient[newClientId] = userId;

            if (context.PlayerAvatars.TryGetValue(oldClientId, out string savedAvatar))
            {
                avatarId = savedAvatar;
                context.PlayerAvatars.Remove(oldClientId);
            }
            context.PlayerAvatars[newClientId] = avatarId;

            if (context.PlayerTeams.TryGetValue(oldClientId, out PlayerTeam savedTeam))
            {
                team = savedTeam;
                context.PlayerTeams.Remove(oldClientId);
            }
            context.PlayerTeams[newClientId] = team;

            Debug.Log($"[MATCH] Updated context info for Room={roomId}: ClientId {oldClientId} -> {newClientId} (PlayerId={playerId})");
        }
        [ContextMenu("Debug Active Matches")]
        private void DebugActiveMatches()
        {
            Debug.Log($"[MATCH] Active matches: {matches.Count}");

            foreach (var pair in matches)
            {
                Debug.Log(
                    $"[MATCH] Room={pair.Key} | " +
                    $"Players={pair.Value.PlayerIds.Count}"
                );
            }
        }
    }
}
