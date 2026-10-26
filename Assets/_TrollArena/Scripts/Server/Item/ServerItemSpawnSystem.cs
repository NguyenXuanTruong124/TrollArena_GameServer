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
        private GameRoom activeMatchRoom;
        [Header("Shared Gift Spawn Anchors")]
        [SerializeField] private Transform[] villageItemAnchors;
        [SerializeField] private Transform[] lakeItemAnchors;
        [SerializeField] private Transform[] caveItemAnchors;

        [Header("Item Spawn Spacing")]
        [SerializeField] private float minItemSpawnDistance = 1.5f;

        private int currentSpawnPhase;

        private readonly Dictionary<NetworkObject, int> itemSpawnPhases = new();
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


        private void HandleRoomRemoved(GameRoom room)
        {
            if (room != null && activeMatchRoom == room)
                Stop();
        }
        public void Initialize(GameRoom room)
        {
            if (isRunning || room == null)
                return;

            if (NetworkManager.Singleton == null ||
                !NetworkManager.Singleton.IsServer)
                return;

            activeMatchRoom = room;

            currentSpawnPhase = 0;
            itemSpawnPhases.Clear();

            isRunning = true;

            RefreshSpawnPhase();
            SpawnMissingItems();

            spawnRoutine = StartCoroutine(SpawnRoutine());
        }
        private Transform[] GetItemAnchorsForPhase(int phase)
        {
            return phase switch
            {
                1 => villageItemAnchors,
                2 => lakeItemAnchors,
                3 => caveItemAnchors,
                _ => null
            };
        }
        private IEnumerator SpawnRoutine()
        {
            while (isRunning)
            {
                yield return new WaitForSeconds(respawnCheckInterval);

                CleanupDestroyedItems();
                RefreshSpawnPhase();
                SpawnMissingItems(1);
            }
        }
        private int ResolveSpawnPhase()
        {
            if (activeMatchRoom == null ||
                NetworkManager.Singleton == null)
                return 0;

            double elapsed = System.Math.Max(
                0d,
                NetworkManager.Singleton.ServerTime.Time
                    - activeMatchRoom.MatchStartTime
            );

            if (elapsed < 240d) return 1;
            if (elapsed < 480d) return 2;

            return 3;
        }

        private void RefreshSpawnPhase()
        {
            int newPhase = ResolveSpawnPhase();

            if (newPhase == currentSpawnPhase)
                return;

            int oldPhase = currentSpawnPhase;
            currentSpawnPhase = newPhase;

            Debug.Log(
                $"[ITEM PHASE] {oldPhase} -> {newPhase}"
            );

            // Spawn quota của vùng mới ngay khi chuyển Phase.
            if (isRunning)
                SpawnMissingItems();
        }

        private Transform[] GetAnchorsForPhase()
        {
            return currentSpawnPhase switch
            {
                1 => villageItemAnchors,
                2 => lakeItemAnchors,
                3 => caveItemAnchors,
                _ => null
            };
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

            int phaseItemCount = 0;

            foreach (NetworkObject item in spawnedItems)
            {
                if (item == null || !item.IsSpawned)
                    continue;

                if (itemSpawnPhases.TryGetValue(item, out int phase) &&
                    phase == currentSpawnPhase)
                {
                    phaseItemCount++;
                }
            }

            int missingCount = maxItems - phaseItemCount;
            int spawnCount = Mathf.Min(missingCount, maxSpawnPerCall);

            if (spawnCount <= 0)
                return;

            List<Vector3> playerPositions = GetPlayerPositions();

            if (playerPositions.Count == 0)
                return;

            for (int i = 0; i < spawnCount; i++)
            {
                Transform[] anchors = GetAnchorsForPhase();

                if (anchors == null || anchors.Length == 0)
                {
                    Debug.LogWarning(
                        $"[ITEM SPAWN] No anchors for Phase {currentSpawnPhase}");
                    break;
                }

                List<Vector3> candidates = new();

                foreach (Transform anchor in anchors)
                {
                    if (anchor == null)
                        continue;

                    bool occupied = false;

                    foreach (NetworkObject item in spawnedItems)
                    {
                        if (item == null || !item.IsSpawned)
                            continue;

                        Vector3 a = anchor.position;
                        Vector3 b = item.transform.position;

                        a.y = 0f;
                        b.y = 0f;

                        if (Vector3.Distance(a, b) < minItemSpawnDistance)
                        {
                            occupied = true;
                            break;
                        }
                    }

                    if (!occupied)
                        candidates.Add(anchor.position);
                }

                candidates = spawnRegistry.FilterAvailablePositions(candidates);

                if (candidates.Count == 0)
                {
                    Debug.LogWarning(
                        $"[ITEM SPAWN] No available anchors in Phase {currentSpawnPhase}");
                    break;
                }

                Vector3 bestPosition =
                    candidates[Random.Range(0, candidates.Count)];

                Dictionary<NetworkObject, int> activeCounts =
                    GetActiveItemCounts();

                ItemSpawnDefinition selected =
                    weightedSelector.Select(itemDefinitions, activeCounts);

                if (selected == null)
                    break;

                Debug.Log(
                    $"[ITEM SPAWN] Selected={selected.itemName} | " +
                    $"Rarity={selected.rarity} | " +
                    $"Position={bestPosition}"
                );

                SpawnItem(selected.prefab, bestPosition);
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
            itemSpawnPhases[instance] = currentSpawnPhase;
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
                itemSpawnPhases.Remove(item);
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
            spawnedItems.Clear();
            itemSpawnPhases.Clear();

            currentSpawnPhase = 0;
            activeMatchRoom = null;
            Debug.Log("[ITEM SPAWN] Stopped.");
        }

        private void HandleRoomStateChanged(GameRoom room)
        {
            if (room == null)
                return;

            switch (room.RoomState)
            {
                case RoomState.IN_MATCH:
                    Initialize(room);
                    break;

                case RoomState.ENDED:
                    if (activeMatchRoom == room)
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