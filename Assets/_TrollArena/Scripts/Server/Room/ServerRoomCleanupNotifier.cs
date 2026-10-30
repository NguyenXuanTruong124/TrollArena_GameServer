
using System;
using System.Collections;
using TrollArena.Server.Room;
using TrollArena.Shared.Room;
using UnityEngine;
using UnityEngine.Networking;

namespace TrollArena.Server.Room
{
    public class ServerRoomCleanupNotifier : MonoBehaviour
    {
        [SerializeField] private RoomManager roomManager;

        private string managerUrl;
        private string cleanupToken;
        private bool cleanupRequested;

        private void Awake()
        {
            managerUrl = Environment.GetEnvironmentVariable(
                "TROLLARENA_MANAGER_URL"
            );

            cleanupToken = Environment.GetEnvironmentVariable(
                "TROLLARENA_CLEANUP_TOKEN"
            );
        }

        private void OnEnable()
        {
            if (roomManager != null)
                roomManager.RoomRemoved += HandleRoomRemoved;
            else
                Debug.LogError(
                    "[ROOM CLEANUP] RoomManager is missing."
                );
        }

        private void OnDisable()
        {
            if (roomManager != null)
                roomManager.RoomRemoved -= HandleRoomRemoved;
        }

        private void HandleRoomRemoved(GameRoom room)
        {
            if (room == null || cleanupRequested)
                return;

            cleanupRequested = true;

            Debug.Log(
                $"[ROOM CLEANUP] Empty room detected: {room.RoomId}"
            );

            StartCoroutine(NotifyServerManager(room.RoomId));
        }

        private IEnumerator NotifyServerManager(string roomId)
        {
            if (string.IsNullOrWhiteSpace(managerUrl) ||
                string.IsNullOrWhiteSpace(cleanupToken))
            {
                Debug.LogError(
                    "[ROOM CLEANUP] Manager URL or token missing."
                );

                cleanupRequested = false;
                yield break;
            }

            string url =
                $"{managerUrl.TrimEnd('/')}/api/internal/rooms/{roomId}/cleanup";

            using (var request = new UnityWebRequest(url, "POST"))
            {
                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = 5;

                request.SetRequestHeader(
                    "X-Cleanup-Token",
                    cleanupToken
                );

                yield return request.SendWebRequest();

                if (request.result == UnityWebRequest.Result.Success)
                {
                    Debug.Log(
                        $"[ROOM CLEANUP] Cleanup accepted. Room={roomId}"
                    );
                }
                else
                {
                    Debug.LogError(
                        $"[ROOM CLEANUP] Request failed. " +
                        $"Room={roomId}, HTTP={request.responseCode}, " +
                        $"Error={request.error}"
                    );

                    cleanupRequested = false;
                }
            }
        }
    }
}
