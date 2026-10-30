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
        private sealed class RoomItemSpawnState
        {
            public GameRoom Room;
            public Coroutine SpawnRoutine;
            public bool IsRunning;
            public int CurrentSpawnPhase;

            public readonly List<NetworkObject> SpawnedItems = new();

            public readonly Dictionary<NetworkObject, NetworkObject> SpawnedItemPrefabs = new();

            public readonly Dictionary<NetworkObject, int> ItemSpawnPhases = new();
        }

        private readonly Dictionary<string, RoomItemSpawnState> roomSpawnStates = new();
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
        private readonly WeightedItemSelector weightedSelector = new();
        [Header("Shared Gift Spawn Anchors")]
        [SerializeField] private Transform[] villageItemAnchors;
        [SerializeField] private Transform[] lakeItemAnchors;
        [SerializeField] private Transform[] caveItemAnchors;

        [Header("Item Spawn Spacing")]
        [SerializeField] private float minItemSpawnDistance = 1.5f;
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

            foreach (string roomId in
             new List<string>(roomSpawnStates.Keys))
            {
                StopRoomSpawn(roomId);
            }
        }


        private void HandleRoomRemoved(GameRoom room)
        {
            if (room == null) return;
            StopRoomSpawn(room.RoomId);
        }
        public void StartRoomSpawn(GameRoom room)
        {
            if (room == null ||
                room.RoomState != RoomState.IN_MATCH ||
                roomSpawnStates.ContainsKey(room.RoomId))
                return;

            if (NetworkManager.Singleton == null ||
                !NetworkManager.Singleton.IsServer)
                return;

            RoomItemSpawnState state = new RoomItemSpawnState
            {
                Room = room,
                IsRunning = true,
                CurrentSpawnPhase = 0
            };

            roomSpawnStates.Add(room.RoomId, state);

            RefreshSpawnPhase(state);
            SpawnMissingItems(state);

            state.SpawnRoutine = StartCoroutine(SpawnRoutine(state));

            Debug.Log($"[ITEM SPAWN] Started Room={room.RoomId}");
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
        private IEnumerator SpawnRoutine(RoomItemSpawnState state)
        {
            while (state.IsRunning)
            {
                yield return new WaitForSeconds(respawnCheckInterval);

                if (!state.IsRunning)
                    yield break;

                CleanupDestroyedItems(state);
                RefreshSpawnPhase(state);
                SpawnMissingItems(state, 1);
            }
        }
        private int ResolveSpawnPhase(RoomItemSpawnState state)
        {
            if (state.Room == null ||
                NetworkManager.Singleton == null)
                return 0;

            double elapsed = System.Math.Max(
                0d,
                NetworkManager.Singleton.ServerTime.Time
                    - state.Room.MatchStartTime
            );

            if (elapsed < 240d) return 1;
            if (elapsed < 480d) return 2;

            return 3;
        }

        private void RefreshSpawnPhase(RoomItemSpawnState state)
        {
            int newPhase = ResolveSpawnPhase(state);

            if (newPhase == state.CurrentSpawnPhase)
                return;

            int oldPhase = state.CurrentSpawnPhase;
            state.CurrentSpawnPhase = newPhase;

            Debug.Log(
    $"[ITEM PHASE] Room={state.Room.RoomId} | " +
    $"{oldPhase} -> {newPhase}"
);
            if (state.IsRunning)
                SpawnMissingItems(state);
        }

        private Transform[] GetAnchorsForPhase(RoomItemSpawnState state)
        {
            return state.CurrentSpawnPhase switch
            {
                1 => villageItemAnchors,
                2 => lakeItemAnchors,
                3 => caveItemAnchors,
                _ => null
            };
        }
        private void SpawnMissingItems(RoomItemSpawnState state, int maxSpawnPerCall = int.MaxValue)
        {
            if (!state.IsRunning || state.Room == null)
                return;

            if (itemDefinitions.Count == 0 || positionSampler == null ||
                spawnRegistry == null)
            {
                Debug.LogWarning("[ITEM SPAWN] Missing dependencies.");
                return;
            }

            CleanupDestroyedItems(state);

            int playerCount = state.Room.Players.Count;
            int maxItems = GetMaxItemsForPlayerCount(playerCount);

            int phaseItemCount = 0;

            foreach (NetworkObject item in state.SpawnedItems)
            {
                if (item == null || !item.IsSpawned)
                    continue;

                if (state.ItemSpawnPhases.TryGetValue(item, out int phase) &&
                    phase == state.CurrentSpawnPhase)
                {
                    phaseItemCount++;
                }
            }

            int missingCount = maxItems - phaseItemCount;
            int spawnCount = Mathf.Min(missingCount, maxSpawnPerCall);

            if (spawnCount <= 0)
                return;

            List<Vector3> playerPositions = GetPlayerPositions(state);

            if (playerPositions.Count == 0)
                return;

            for (int i = 0; i < spawnCount; i++)
            {
                Transform[] anchors = GetAnchorsForPhase(state);

                if (anchors == null || anchors.Length == 0)
                {
                    Debug.LogWarning(
                        $"[ITEM SPAWN] No anchors for Phase {state.CurrentSpawnPhase}");
                    break;
                }

                List<Vector3> candidates = new();

                foreach (Transform anchor in anchors)
                {
                    if (anchor == null)
                        continue;

                    bool occupied = false;

                    foreach (NetworkObject item in state.SpawnedItems)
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

                candidates = spawnRegistry.FilterAvailablePositions(state.Room.RoomId, candidates);

                if (candidates.Count == 0)
                {
                    Debug.LogWarning(
                        $"[ITEM SPAWN] No available anchors in Phase {state.CurrentSpawnPhase}");
                    break;
                }

                Vector3 bestPosition =
                    candidates[Random.Range(0, candidates.Count)];

                Dictionary<NetworkObject, int> activeCounts =
                    GetActiveItemCounts(state);

                ItemSpawnDefinition selected =
                    weightedSelector.Select(itemDefinitions, activeCounts);

                if (selected == null)
                    break;

                Debug.Log(
                    $"[ITEM SPAWN] Selected={selected.itemName} | " +
                    $"Rarity={selected.rarity} | " +
                    $"Position={bestPosition}"
                );

                SpawnItem(state, selected.prefab, bestPosition);
            }
        }

        private void SpawnItem(
            RoomItemSpawnState state,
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
            spawnRegistry.Register(state.Room.RoomId, instance);
            state.SpawnedItems.Add(instance);
            state.SpawnedItemPrefabs.Add(instance, prefab);
            state.ItemSpawnPhases[instance] = state.CurrentSpawnPhase;
            Debug.Log(
    $"[ITEM SPAWN] Room={state.Room.RoomId} | " +
    $"Item={prefab.name} | " +
    $"Current={state.SpawnedItems.Count}"
);
        }

        private void CleanupDestroyedItems(RoomItemSpawnState state)
        {
            List<NetworkObject> invalidItems = new();

            foreach (NetworkObject item in state.SpawnedItems)
            {
                if (item == null || !item.IsSpawned)
                    invalidItems.Add(item);
            }

            foreach (NetworkObject item in invalidItems)
            {
                state.SpawnedItems.Remove(item);
                state.SpawnedItemPrefabs.Remove(item);
                state.ItemSpawnPhases.Remove(item);
            }
        }

        public void StopRoomSpawn(string roomId)
        {
            if (!roomSpawnStates.TryGetValue(
                roomId, out RoomItemSpawnState state))
                return;

            state.IsRunning = false;

            if (state.SpawnRoutine != null)
            {
                StopCoroutine(state.SpawnRoutine);
                state.SpawnRoutine = null;
            }

            foreach (NetworkObject item in state.SpawnedItems)
            {
                if (item != null && item.IsSpawned)
                {
                    item.Despawn(true);
                }
            }
            foreach (NetworkObject item in state.SpawnedItems)
            {
                if (item != null && spawnRegistry != null)
                {
                    spawnRegistry.Unregister(roomId, item);
                }
            }
            state.SpawnedItems.Clear();
            state.SpawnedItemPrefabs.Clear();
            state.ItemSpawnPhases.Clear();

            roomSpawnStates.Remove(roomId);

            Debug.Log(
                $"[ITEM SPAWN] Stopped Room={roomId} | " +
                $"Active Rooms={roomSpawnStates.Count}"
            );
        }

        private void HandleRoomStateChanged(GameRoom room)
        {
            if (room == null) return;

            switch (room.RoomState)
            {
                case RoomState.IN_MATCH:
                    StartRoomSpawn(room);
                    break;
                case RoomState.LOBBY:
                case RoomState.ENDED:
                    StopRoomSpawn(room.RoomId);
                    break;
            }
        }
        private Dictionary<NetworkObject, int> GetActiveItemCounts(RoomItemSpawnState state)
        {
            Dictionary<NetworkObject, int> counts = new();

            foreach (var pair in state.SpawnedItemPrefabs)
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
        private List<Vector3> GetPlayerPositions(RoomItemSpawnState state)
        {
            List<Vector3> positions = new();

            if (state.Room == null || sessionManager == null)
                return positions;

            foreach (RoomPlayer player in state.Room.Players.Values)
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