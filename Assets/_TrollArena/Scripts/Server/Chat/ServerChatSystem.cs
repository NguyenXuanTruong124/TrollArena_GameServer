using System;
using System.Collections.Generic;
using System.Text;
using TrollArena.Server.Room;
using TrollArena.Shared.Chat;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Chat
{
    public class ServerChatSystem : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField]
        private PlayerSessionManager sessionManager;

        [Header("Chat Settings")]
        [SerializeField, Min(0.1f)]
        private float messageCooldown = 0.8f;

        private const int MaxMessageLength = 120;

        private readonly Dictionary<string, double> nextAllowedMessageTimes = new();

        private string currentMatchSessionId;
        private void OnEnable()
        {
            ChatNetworkBridge.ChatRequested += HandleChatRequested;
        }

        private void OnDisable()
        {
            ChatNetworkBridge.ChatRequested -= HandleChatRequested;
        }
        public bool TryCreateMessage(
            ulong senderClientId,
            ChatChannel channel,
            FixedString512Bytes content,
            FixedString64Bytes matchSessionId,
            out ChatMessage message,
            out List<ulong> recipients)
        {
            message = default;
            recipients = null;

            NetworkManager networkManager = NetworkManager.Singleton;

            if (networkManager == null || !networkManager.IsServer)
                return false;

            if (sessionManager == null)
                return false;

            RoomManager roomManager = RoomManager.Instance;

            if (roomManager == null)
                return false;
            if (!roomManager.TryGetRoomByClientId(senderClientId, out GameRoom room))
                return false;

            if (room == null || room.RoomState != RoomState.IN_MATCH || string.IsNullOrEmpty(room.MatchSessionId))
                return false;
            if (room.MatchSessionId != matchSessionId.ToString())
                return false;
            double now = networkManager.ServerTime.Time;

            if (now >= room.MatchEndTime)
                return false;

            if (!room.Players.TryGetValue(senderClientId, out RoomPlayer sender))
                return false;

            if (!CanParticipateInChat(room, sender, networkManager))
                return false;

            if (currentMatchSessionId != room.MatchSessionId)
            {
                currentMatchSessionId = room.MatchSessionId;
                nextAllowedMessageTimes.Clear();
            }

            if (nextAllowedMessageTimes.TryGetValue(sender.UserId, out double nextAllowedTime) && now < nextAllowedTime)
                return false;

            nextAllowedMessageTimes[sender.UserId] = now + messageCooldown;

            if (channel != ChatChannel.All && channel != ChatChannel.Team)
                return false;

            if (channel == ChatChannel.Team && (room.GameMode != GameMode.TEAM_2V2 || sender.PlayerTeam == PlayerTeam.NONE))
                return false;

            string text = content.ToString().Trim();

            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxMessageLength)
                return false;

            foreach (char character in text)
            {
                if (char.IsControl(character))
                    return false;
            }

            recipients = new List<ulong>(room.MaxPlayers);

            foreach (RoomPlayer participant in room.MatchParticipants.Values)
            {
                if (!CanParticipateInChat(room, participant, networkManager))
                    continue;

                if (channel == ChatChannel.Team && participant.PlayerTeam != sender.PlayerTeam)
                    continue;

                recipients.Add(participant.ClientId);
            }

            if (recipients.Count == 0)
            {
                recipients = null;
                return false;
            }

            string senderName = sender.PlayerId;

            if (string.IsNullOrWhiteSpace(senderName) || Encoding.UTF8.GetByteCount(senderName) > 125)
            {
                senderName = "Player";
            }

            message = new ChatMessage
            {
                SenderClientId = senderClientId,
                SenderName = new FixedString128Bytes(senderName),
                Channel = channel,
                Content = new FixedString512Bytes(text),
                ServerTimestamp = now,
                MatchSessionId = new FixedString64Bytes(room.MatchSessionId)
            };

            return true;
        }

        private bool CanParticipateInChat(GameRoom room, RoomPlayer participant, NetworkManager networkManager)
        {
            if (participant == null || !participant.IsConnected || string.IsNullOrEmpty(participant.UserId))
                return false;

            ulong clientId = participant.ClientId;

            if (!networkManager.ConnectedClients.ContainsKey(clientId))
                return false;

            if (!sessionManager.TryGetSession(clientId, out var session))
                return false;

            if (session == null || session.HasRequestedPermanentLeave || session.UserId != participant.UserId)
                return false;

            if (!room.TryGetOriginalPlayer(participant.UserId, out RoomPlayer originalParticipant))
                return false;

            if (!ReferenceEquals(
                    originalParticipant, participant))
                return false;

            if (!room.Players.TryGetValue(
                    clientId,
                    out RoomPlayer currentParticipant))
                return false;

            if (!ReferenceEquals(
                    currentParticipant, participant))
                return false;

            NetworkObject character = participant.PlayerObject;

            if (character == null || !character.IsSpawned)
                return false;

            NetworkPlayerMovement movement = character.GetComponent<NetworkPlayerMovement>();

            if (movement == null) return false;

            return movement.ServerCanAcceptGameplayInput(clientId);
        }

        private void HandleChatRequested(
            ulong senderClientId,
            ChatChannel channel,
            FixedString512Bytes content,
            FixedString64Bytes matchSessionId,
            ChatNetworkBridge bridge)
        {
            if (bridge == null || !bridge.IsServer || !bridge.IsSpawned)
                return;

            if (!TryCreateMessage(senderClientId, channel, content, matchSessionId, out ChatMessage message, out List<ulong> recipients))
                return;

            foreach (ulong clientId in recipients)
            {
                bridge.SendToClient(clientId, message);
            }

            Debug.Log($"[CHAT] Sender={senderClientId} | Channel={channel} | Recipients={recipients.Count}");
        }
    }
}