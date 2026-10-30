using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using TrollArena.Server.Room;
using TrollArena.Shared.Room;

public class ServerRoomCleanupNotifier : MonoBehaviour
{
    [SerializeField] private RoomManager roomManager;
    [SerializeField] private string managerUrl = "http://127.0.0.1:5000";
    [SerializeField] private string cleanupToken;

    private void OnEnable()
    {
        if (roomManager != null)
            roomManager.RoomRemoved += HandleRoomRemoved;
    }

    private void OnDisable()
    {
        if (roomManager != null)
            roomManager.RoomRemoved -= HandleRoomRemoved;
    }

    private void HandleRoomRemoved(GameRoom room)
    {
        if (room == null)
            return;

        StartCoroutine(NotifyCleanup(room.RoomId));
    }

    private IEnumerator NotifyCleanup(string roomId)
    {
        string url = $"{managerUrl}/api/internal/rooms/{roomId}/cleanup";

        using var request = new UnityWebRequest(url, "POST");
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("X-Cleanup-Token", cleanupToken);

        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError(
                $"[ROOM CLEANUP] Failed: {request.error}"
            );
        }
    }
}