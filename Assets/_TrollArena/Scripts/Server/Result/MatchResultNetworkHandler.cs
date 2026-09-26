using System.Collections.Generic;
using TrollArena.Server.Room;
using TrollArena.Shared.Result;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Result
{
    public class MatchResultNetworkHandler : MonoBehaviour
    {
        [SerializeField] private RoomManager roomManager;
        [SerializeField] private MatchResultSystem matchResultSystem;
        private MatchResultNetworkBridge bridge;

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

            if (matchResultSystem == null)
            {
                Debug.LogError("[MATCH RESULT] MatchResultSystem is null.");
                return;
            }

            if (bridge == null || !bridge.IsSpawned)
            {
                Debug.LogError("[MATCH RESULT] Network bridge is not ready.");
                return;
            }

            if (!matchResultSystem.TryBuildMatchResult(
                room,
                out MatchResultSnapshot snapshot))
            {
                Debug.LogError("[MATCH RESULT] Failed to build match result.");
                return;
            }

            List<ulong> clientIds = new(room.Players.Keys);

            if (clientIds.Count == 0)
            {
                return;
            }

            bridge.SyncMatchResultRpc(
                snapshot,
                bridge.RpcTarget.Group(
                    clientIds,
                    RpcTargetUse.Temp
                )
            );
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
