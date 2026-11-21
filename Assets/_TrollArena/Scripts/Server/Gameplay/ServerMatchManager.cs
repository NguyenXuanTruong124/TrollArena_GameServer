using System;
using System.Collections.Generic;
using TrollArena.Server.Gift;
using TrollArena.Server.Room;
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
                Debug.LogError(
            $"[MATCH] Cannot start new match. " +
            $"Old context still exists: {room.RoomId}");
                return;
            }
            if (serverMapController == null)
            {
                Debug.LogError("[MATCH] ServerMapController missing.");
                return;
            }
            if (!serverMapController.ActivateMap(room.SelectedMapId))
            {
                Debug.LogError(
                    $"[MATCH] Failed to activate map {room.SelectedMapId} " +
                    $"for Room={room.RoomId}");
                return;
            }

            MatchContext context = new MatchContext(room);

            matches.Add(room.RoomId, context);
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