using TrollArena.Server.Item;
using TrollArena.Server.Room;
using TrollArena.Shared.Room;
using UnityEngine;

public class ServerGameplayCoordinator : MonoBehaviour
{
    [SerializeField] private RoomManager roomManager;
    [SerializeField] private ServerItemSpawnSystem itemSpawnSystem;
    private RoomState lastState = RoomState.LOBBY;

    private void OnEnable()
    {
        roomManager.RoomStateChanged += HandleRoomStateChanged;
    }

    private void OnDisable()
    {
        if (roomManager != null)
        {
            roomManager.RoomStateChanged -= HandleRoomStateChanged;
        }
    }

    private void HandleRoomStateChanged(GameRoom room)
    {
        if (room == null) return;
        RoomState newState = room.RoomState;
        if (newState == lastState)
        {
            return;
        }
        RoomState previousState = lastState;
        lastState = newState;
        if (newState == RoomState.IN_MATCH)
        {
            itemSpawnSystem.Initialize(room);
        }
        else if (
            previousState == RoomState.IN_MATCH &&
            newState == RoomState.ENDED)
        {
        }
    }
}