using System.Collections.Generic;
using TrollArena.Server.Item;
using TrollArena.Server.Room;
using TrollArena.Shared.Room;
using UnityEngine;

public class ServerGameplayCoordinator : MonoBehaviour
{
    [SerializeField] private RoomManager roomManager;
    [SerializeField] private ServerItemSpawnSystem itemSpawnSystem;
    private readonly Dictionary<string, RoomState> roomStates = new();
    private void OnEnable()
    {
        if (roomManager != null)
        {
            roomManager.RoomStateChanged += HandleRoomStateChanged;
            roomManager.RoomRemoved += HandleRoomRemoved;
        }
    }

    private void OnDisable()
    {
        if (roomManager != null)
        {
            roomManager.RoomStateChanged -= HandleRoomStateChanged;
            roomManager.RoomRemoved -= HandleRoomRemoved;
            roomStates.Clear();
        }
    }

    private void HandleRoomStateChanged(GameRoom room)
    {
        if (room == null) return;
        string roomId = room.RoomId;
        RoomState newState = room.RoomState;
        if (roomStates.TryGetValue(roomId, out RoomState previousState)
            && previousState == newState)
        {
            return;
        }
        roomStates[roomId] = newState;

        Debug.Log(
            $"[GAMEPLAY] Room={roomId} | State={newState}"
        );

        switch (newState)
        {
            case RoomState.IN_MATCH:
                // Tạm thời chỉ ghi log.
                // Item Spawn sẽ được điều phối sau khi hỗ trợ multi-room.
                Debug.Log($"[MATCH START] Room={roomId}");
                break;

            case RoomState.ENDED:
                Debug.Log($"[MATCH END] Room={roomId}");
                break;

            case RoomState.LOBBY:
                Debug.Log($"[MATCH LOBBY] Room={roomId}");
                break;
        }

    }

    private void HandleRoomRemoved(GameRoom room)
    {
        if (room == null)
            return;

        roomStates.Remove(room.RoomId);

        Debug.Log($"[ROOM REMOVED] Room={room.RoomId}");
    }
}
