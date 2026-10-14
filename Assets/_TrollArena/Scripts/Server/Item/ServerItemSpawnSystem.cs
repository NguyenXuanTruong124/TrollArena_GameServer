using System.Collections;
using System.Collections.Generic;
using TrollArena.Server.Room;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Item
{
    public class ServerItemSpawnSystem : MonoBehaviour
    {
        [SerializeField]
        private List<ItemSpawnPoint> spawnPoints = new();

        [SerializeField]
        private List<NetworkObject> itemPrefabs = new();

        [Header("Spawn Settings")]
        [SerializeField]
        private int maxItemsOnMap = 5;

        [SerializeField]
        private float respawnCheckInterval = 5f;

        private readonly List<NetworkObject> spawnedItems = new();

        private Coroutine spawnRoutine;
        private bool isRunning;
        [SerializeField] private RoomManager roomManager;

        private void OnEnable()
        {
            if (roomManager == null)
                return;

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

            Stop();
        }

        private void HandleRoomStateChanged(GameRoom room)
        {
            if (room == null)
                return;

            if (room.RoomState == RoomState.ENDED)
                Stop();
        }

        private void HandleRoomRemoved(GameRoom room)
        {
            if (room == null)
                return;

            Stop();
        }
        public void Initialize()
        {
            if(isRunning) return;
            isRunning = true;
            SpawnMissingItems();
            spawnRoutine = StartCoroutine(SpawnRoutine());
        }

        private IEnumerator SpawnRoutine()
        {
            while (isRunning)
            {
                yield return new WaitForSeconds(
                    respawnCheckInterval
                );

                CleanupDestroyedItems();

                SpawnMissingItems();
            }
        }

        private void SpawnMissingItems()
        {
            if (!isRunning)
                return;

            if (spawnPoints.Count == 0)
            {
                Debug.LogWarning(
                    "[ITEM SPAWN] No spawn points configured."
                );
                return;
            }

            if (itemPrefabs.Count == 0)
            {
                Debug.LogWarning(
                    "[ITEM SPAWN] No item prefabs configured."
                );
                return;
            }

            CleanupDestroyedItems();

            int missingCount =
                maxItemsOnMap - spawnedItems.Count;

            if (missingCount <= 0)
                return;

            List<ItemSpawnPoint> availablePoints =
                GetAvailableSpawnPoints();

            int spawnCount =
                Mathf.Min(
                    missingCount,
                    availablePoints.Count
                );

            for (int i = 0; i < spawnCount; i++)
            {
                int pointIndex =
                    Random.Range(
                        0,
                        availablePoints.Count
                    );

                ItemSpawnPoint point =
                    availablePoints[pointIndex];

                availablePoints.RemoveAt(
                    pointIndex
                );

                NetworkObject prefab =
                    itemPrefabs[
                        Random.Range(
                            0,
                            itemPrefabs.Count
                        )
                    ];

                SpawnItem(prefab, point);
            }
        }

        private List<ItemSpawnPoint>
            GetAvailableSpawnPoints()
        {
            List<ItemSpawnPoint> available =
                new(spawnPoints);

            foreach (NetworkObject item in spawnedItems)
            {
                if (item == null)
                    continue;

                available.RemoveAll(
                    point =>
                        Vector3.Distance(
                            point.Position,
                            item.transform.position
                        ) < 0.5f
                );
            }

            return available;
        }

        private void SpawnItem(
            NetworkObject prefab,
            ItemSpawnPoint point)
        {
            NetworkObject instance =
                Instantiate(
                    prefab,
                    point.Position,
                    point.Rotation
                );

            instance.Spawn();

            spawnedItems.Add(instance);

            Debug.Log(
                $"[ITEM SPAWN] Spawned " +
                $"{prefab.name} at {point.Position}. " +
                $"Current={spawnedItems.Count}/{maxItemsOnMap}"
            );
        }

        private void CleanupDestroyedItems()
        {
            spawnedItems.RemoveAll(
                item =>
                    item == null ||
                    !item.IsSpawned
            );
        }

        public void Stop()
        {
            Debug.Log(
    $"[ITEM CLEANUP] Stop called | " +
    $"TrackedItems={spawnedItems.Count} | " +
    $"IsRunning={isRunning}"
);
            isRunning = false;

            if (spawnRoutine != null)
            {
                StopCoroutine(spawnRoutine);
                spawnRoutine = null;
            }

            foreach (NetworkObject item in spawnedItems)
            {
                if (item != null &&
                    item.IsSpawned)
                {
                    item.Despawn(true);
                }
            }

            spawnedItems.Clear();

            Debug.Log("[ITEM SPAWN] Stopped.");
        }
    }
}