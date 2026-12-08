using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Chat
{
    public class ChatNetworkBridge : NetworkBehaviour
    {
        public static ChatNetworkBridge Instance { get; private set; }

        public static event Action<ulong, ChatChannel, FixedString512Bytes, FixedString64Bytes, ChatNetworkBridge> ChatRequested;

        public static event Action<ChatMessage> ChatMessageReceived;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (Instance != null && Instance != this)
            {
                Debug.LogError("[CHAT] Duplicate ChatNetworkBridge.");
                return;
            }

            Instance = this;

            Debug.Log($"[CHAT] Network bridge spawned. IsServer={IsServer}, IsClient={IsClient}");
        }

        public override void OnNetworkDespawn()
        {
            if (Instance == this)
                Instance = null;

            base.OnNetworkDespawn();
        }

        [Rpc(SendTo.Server, RequireOwnership = false, Delivery = RpcDelivery.Reliable)]
        public void SendChatRequestRpc(
            ChatChannel channel,
            FixedString512Bytes content,
            FixedString64Bytes matchSessionId,
            RpcParams rpcParams = default)
        {
            if (!IsServer || !IsSpawned || Instance != this)
                return;

            ulong senderClientId = rpcParams.Receive.SenderClientId;

            ChatRequested?.Invoke(senderClientId, channel, content, matchSessionId, this);
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server, Delivery = RpcDelivery.Reliable)]
        public void ReceiveChatMessageRpc(ChatMessage message, RpcParams rpcParams = default)
        {
            if (!IsClient || !IsSpawned || Instance != this)
                return;

            ChatMessageReceived?.Invoke(message);
        }

        public void SendToClient(ulong clientId, ChatMessage message)
        {
            if (!IsServer || !IsSpawned || Instance != this)
                return;

            if (!NetworkManager.ConnectedClients.ContainsKey(clientId))
                return;

            ReceiveChatMessageRpc(message, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }
    }
}