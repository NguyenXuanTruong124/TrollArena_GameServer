using System.Collections;
using System.Collections.Generic;
using TrollArena.Server.Room;
using TrollArena.Server.Spawn;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Item
{
    public class ServerItemSpawnSystem : MonoBehaviour
    {
        [SerializeField]
        private List<ItemSpawnDefinition> itemDefinitions = new();
        [Header("Spawn Settings")]
        [SerializeField]
        private int maxItemsOnMap = 5;

        [SerializeField]
        private float respawnCheckInterval = 5f;
        [SerializeField]
        private RoomManager roomManager;

        [Header("Dynamic Spawn Dependencies")]
        [SerializeField] private PlayerSessionManager sessionManager;
        [SerializeField] private DynamicItemPositionSampler positionSampler;
        [SerializeField] private SpawnPositionRegistry spawnRegistry;

        [Header("Item Spawn Height")]
        [SerializeField] private float itemSpawnHeightOffset = 0.8f;

        private readonly ItemSpawnPositionEvaluator positionEvaluator = new();
        private readonly List<NetworkObject> spawnedItems = new();
        private readonly WeightedItemSelector weightedSelector = new();
        private readonly Dictionary<NetworkObject, NetworkObject> spawnedItemPrefabs = new();
        private Coroutine spawnRoutine;
        private bool isRunning;
        [SerializeField] private RoomManager roomManager;
        private GameRoom activeMatchRoom;

        private void OnEnable()
        {
            if (roomManager != null)
            {
                roomManager.RoomStateChanged += HandleRoomStateChanged;
            }
        }
        public void Initialize()
        {
            if (roomManager == null) return;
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
        public void Initialize(GameRoom room)
        {
            if (isRunning || room == null)
                return;

            activeMatchRoom = room;
            isRunning = true;

            SpawnMissingItems();

            spawnRoutine = StartCoroutine(SpawnRoutine());
        }

        private IEnumerator SpawnRoutine()
        {
            while (isRunning)
            {
                yield return new WaitForSeconds(respawnCheckInterval);

                CleanupDestroyedItems();

                SpawnMissingItems(1);
            }
        }

        private void SpawnMissingItems(int maxSpawnPerCall = int.MaxValue)
        {
            if (!isRunning || activeMatchRoom == null)
                return;

            if (itemDefinitions.Count == 0 || positionSampler == null ||
                spawnRegistry == null)
            {
                Debug.LogWarning("[ITEM SPAWN] Missing dependencies.");
                return;
            }

            CleanupDestroyedItems();

            int playerCount = activeMatchRoom.Players.Count;
            int maxItems = GetMaxItemsForPlayerCount(playerCount);

            int missingCount = maxItems - spawnedItems.Count;
            int spawnCount = Mathf.Min(missingCount, maxSpawnPerCall);

            if (spawnCount <= 0)
                return;

            List<Vector3> playerPositions = GetPlayerPositions();

            if (playerPositions.Count == 0)
                return;

            for (int i = 0; i < spawnCount; i++)
            {
                List<Vector3> existingPositions = new();

                foreach (NetworkObject item in spawnedItems)
                {
                    if (item != null && item.IsSpawned)
                        existingPositions.Add(item.transform.position);
                }

                List<Vector3> candidates =
                    positionSampler.GenerateCandidates(
                        playerPositions,
                        existingPositions
                    );

                candidates = spawnRegistry.FilterAvailablePositions(candidates);

                if (candidates.Count == 0)
                {
                    Debug.LogWarning("[ITEM SPAWN] No valid positions.");
                    break;
                }

                Vector3? bestPosition =
                    positionEvaluator.SelectBestPosition(
                        candidates,
                        playerPositions,
                        positionSampler
                    );

                if (!bestPosition.HasValue)
                    break;

                Dictionary<NetworkObject, int> activeCounts =
                    GetActiveItemCounts();

                ItemSpawnDefinition selected =
                    weightedSelector.Select(itemDefinitions, activeCounts);

                if (selected == null)
                    break;

                Debug.Log(
                    $"[ITEM SPAWN] Selected={selected.itemName} | " +
                    $"Rarity={selected.rarity} | " +
                    $"Position={bestPosition.Value}"
                );

                SpawnItem(selected.prefab, bestPosition.Value);
            }
        }

        private void SpawnItem(
            NetworkObject prefab,
            Vector3 position)
        {
            if (prefab == null)
                return;

            Vector3 spawnPosition = position + Vector3.up * itemSpawnHeightOffset;
            NetworkObject instance =
                Instantiate(
                    prefab,
                    spawnPosition,
                    Quaternion.identity
                );

            instance.Spawn();
            spawnRegistry.Register(instance);
            spawnedItems.Add(instance);
            spawnedItemPrefabs.Add(instance, prefab);
            Debug.Log(
                $"[ITEM SPAWN] Spawned " +
                $"{prefab.name} at {position}. " +
                $"Current={spawnedItems.Count}/{maxItemsOnMap}"
            );
        }

        private void CleanupDestroyedItems()
        {
            List<NetworkObject> invalidItems = new();

            foreach (NetworkObject item in spawnedItems)
            {
                if (item == null || !item.IsSpawned)
                    invalidItems.Add(item);
            }

            foreach (NetworkObject item in invalidItems)
            {
                spawnedItems.Remove(item);
                spawnedItemPrefabs.Remove(item);
            }
        }

        public void Stop()
        {
            isRunning = false;

            if (spawnRoutine != null)
            {
                StopCoroutine(spawnRoutine);
                spawnRoutine = null;
            }

            foreach (NetworkObject item in spawnedItems)
            {
                if (item != null && item.IsSpawned)
                {
                    item.Despawn(true);
                }
            }

            spawnedItemPrefabs.Clear();
            Debug.Log("[ITEM SPAWN] Stopped.");
        }

        private void HandleRoomStateChanged(GameRoom room)
        {
            if (room == null)
                return;

            switch (room.RoomState)
            {
                case RoomState.IN_MATCH:
                    Initialize();
                    break;

                case RoomState.ENDED:
                    Stop();
                    break;
            }
        }
        private Dictionary<NetworkObject, int> GetActiveItemCounts()
        {
            Dictionary<NetworkObject, int> counts = new();

            foreach (var pair in spawnedItemPrefabs)
            {
                NetworkObject instance = pair.Key;
                NetworkObject prefab = pair.Value;

                if (instance == null || !instance.IsSpawned || prefab == null)
                    continue;

                if (!counts.ContainsKey(prefab))
                    counts[prefab] = 0;

                counts[prefab]++;
            }

            return counts;
        }
        private List<Vector3> GetPlayerPositions()
        {
            List<Vector3> positions = new();

            if (activeMatchRoom == null || sessionManager == null)
                return positions;

            foreach (RoomPlayer player in activeMatchRoom.Players.Values)
            {
                if (player == null)
                    continue;

                if (!sessionManager.TryGetSession(
                        player.ClientId, out var session) ||
                    session?.PlayerObject == null)
                    continue;

                positions.Add(session.PlayerObject.transform.position);
            }

            return positions;
        }
        private int GetMaxItemsForPlayerCount(int playerCount)
        {
            return playerCount switch
            {
                2 => 2,
                3 => 3,
                4 => 4,
                _ => 2
            };
        }
    }
}