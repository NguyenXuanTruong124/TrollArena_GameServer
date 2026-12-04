using System.Collections;
using System.Collections.Generic;
using TrollArena.Server.Room;
using TrollArena.Server.Spawn;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Item
{
    public class ServerItemSpawnSystem : MonoBehaviour
    {
        public void ShowRoomToClient(string roomId, ulong clientId)
        {
            if (!roomSpawnStates.TryGetValue(roomId, out RoomItemSpawnState state) ||
                NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer ||
                !NetworkManager.Singleton.ConnectedClients.ContainsKey(clientId)) return;
            foreach (NetworkObject item in new List<NetworkObject>(state.SpawnedItems))
                if (item != null && item.IsSpawned && !item.IsNetworkVisibleTo(clientId)) item.NetworkShow(clientId);
        }
        private sealed class RoomItemSpawnState
        {
            public GameRoom Room;
            public Coroutine SpawnRoutine;
            public bool IsRunning;
            public int CurrentSpawnPhase;
            public double NextMigrationTime;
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
        [Header("Hotspot Spawn Dependencies")]
        [SerializeField] private ServerHotspotController hotspotController;
        [SerializeField] private WeightedRegionSelector regionSelector;
        [SerializeField] private RegionSpawnPositionSampler regionPositionSampler;
        [SerializeField] private PlayerSpawnSystem playerSpawnSystem;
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
        [Header("Item Migration Settings")]
        [SerializeField] private bool enableItemMigration = true;

        [SerializeField, Min(0f)]
        private float migrationDelay = 10f;

        [SerializeField, Min(0.1f)]
        private float migrationCheckInterval = 5f;

        [SerializeField, Min(0f)]
        private float migrationProtectionRadius = 10f;

        [SerializeField, Range(0f, 1f)]
        private float migrationTargetRatio = 0.6f;

        [SerializeField, Min(1)]
        private int maxMigrationPerTick = 2;
        private void OnEnable()
        {
            if (roomManager != null)
            {
                roomManager.RoomStateChanged += HandleRoomStateChanged;
                roomManager.RoomRemoved += HandleRoomRemoved;
            }
            if (playerSpawnSystem != null)
            {
                playerSpawnSystem.PlayersSpawned += HandlePlayersSpawned;
            }
        }

        private void OnDisable()
        {
            if (roomManager != null)
            {
                roomManager.RoomStateChanged -= HandleRoomStateChanged;
                roomManager.RoomRemoved -= HandleRoomRemoved;
            }
            if (playerSpawnSystem != null)
            {
                playerSpawnSystem.PlayersSpawned -= HandlePlayersSpawned;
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
            if (itemDefinitions == null || itemDefinitions.Count == 0 ||
                sessionManager == null || hotspotController == null ||
                !hotspotController.IsRunning || regionSelector == null ||
                regionPositionSampler == null || spawnRegistry == null)
            {
                Debug.LogError(
                    "[ITEM SPAWN] Missing Hotspot dependencies."
                );

                return;
            }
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
                TryMigrateItems(state);
            }
        }
        private int ResolveSpawnPhase(RoomItemSpawnState state)
        {
            if (state.Room == null || hotspotController == null || !hotspotController.IsRunning) return 0;
            return hotspotController.CurrentPhase;

        }

        private void RefreshSpawnPhase(RoomItemSpawnState state)
        {
            if (state == null || !state.IsRunning || state.Room == null)
            {
                return;
            }
            int newPhase = ResolveSpawnPhase(state);

            if (newPhase < 1 || newPhase > 3 || newPhase == state.CurrentSpawnPhase)
            {
                return;
            }
            int oldPhase = state.CurrentSpawnPhase;
            state.CurrentSpawnPhase = newPhase;
            Debug.Log(
        $"[ITEM PHASE] " +
        $"Room={state.Room.RoomId} | " +
        $"{oldPhase} -> {newPhase} | " +
        $"Primary={hotspotController.CurrentHotspot?.RegionName}"
    );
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
            if (state == null || !state.IsRunning || state.Room == null || state.Room.RoomState != RoomState.IN_MATCH) return;

            if (itemDefinitions == null || itemDefinitions.Count == 0 || 
                sessionManager == null || hotspotController == null ||
                !hotspotController.IsRunning || regionSelector == null ||
                regionPositionSampler == null || spawnRegistry == null)
            {
                Debug.LogWarning("[ITEM SPAWN] Missing dependencies.");
                return;
            }

            CleanupDestroyedItems(state);
            MapSpawnRegions mapRegions =
        hotspotController.ActiveRegions;

            SpawnRegion primaryRegion =
                hotspotController.CurrentHotspot;

            SpawnRegion secondaryRegion =
                hotspotController.SecondaryHotspot;

            if (mapRegions == null ||
                primaryRegion == null)
            {
                return;
            }
            int activeItemCount = 0;

            foreach (NetworkObject item in state.SpawnedItems)
            {
                if (item != null && item.IsSpawned)
                {
                    activeItemCount++;
                }
            }

            int playerCount = state.Room.Players.Count;

            int maxItems =
                GetMaxItemsForPlayerCount(playerCount);

            int missingCount =
                maxItems - activeItemCount;

            int spawnCount =
                Mathf.Min(missingCount, maxSpawnPerCall);

            if (spawnCount <= 0)
                return;
            List<Vector3> playerPositions =
                GetPlayerPositions(state);

            if (playerPositions.Count == 0)
                return;

            for (int i = 0; i < spawnCount; i++)
            {
                Dictionary<NetworkObject, int> activeCounts =
                    GetActiveItemCounts(state);

                ItemSpawnDefinition selected =
                    weightedSelector.Select(
                        itemDefinitions,
                        activeCounts
                    );

                if (selected == null)
                    break;

                SpawnResourceType resourceType =
                    selected.resourceType;

                if (resourceType != SpawnResourceType.Item &&
                    resourceType != SpawnResourceType.Buff)
                {
                    Debug.LogWarning(
                        $"[ITEM SPAWN] Invalid resource type | " +
                        $"Item={selected.itemName}"
                    );

                    continue;
                }
                if (!regionSelector.TrySelectRegion(
                    mapRegions,
                    primaryRegion,
                    secondaryRegion,
                    resourceType,
                    out SpawnRegion selectedRegion))
                {
                    Debug.LogWarning(
                        $"[ITEM SPAWN] Cannot select region | " +
                        $"Item={selected.itemName}"
                    );

                    continue;
                }
                if (!regionPositionSampler.TrySamplePosition(
                    state.Room.RoomId,
                    selectedRegion,
                    playerPositions,
                    out Vector3 groundPosition))
                {
                    Debug.LogWarning(
                        $"[ITEM SPAWN] No valid position | " +
                        $"Item={selected.itemName} | " +
                        $"Region={selectedRegion.RegionName}"
                    );

                    continue;
                }
                Vector3 finalPosition =
                    groundPosition +
                    Vector3.up * itemSpawnHeightOffset;

                if (!spawnRegistry.IsPositionAvailable(
                    state.Room.RoomId,
                    finalPosition))
                {
                    continue;
                }
                SpawnItem(
                    state,
                    selected.prefab,
                    groundPosition
                );

                Debug.Log(
                    $"[DYNAMIC ITEM] " +
                    $"Room={state.Room.RoomId} | " +
                    $"Phase={hotspotController.CurrentPhase} | " +
                    $"Item={selected.itemName} | " +
                    $"Resource={resourceType} | " +
                    $"Rarity={selected.rarity} | " +
                    $"Region={selectedRegion.RegionName} | " +
                    $"Position={finalPosition}"
                );
            }
        }

        private bool SpawnItem(
            RoomItemSpawnState state,
            NetworkObject prefab,
            Vector3 position)
        {
            if (state == null || !state.IsRunning || state.Room == null || prefab == null || spawnRegistry == null)
                return false;

            Vector3 spawnPosition = position + Vector3.up * itemSpawnHeightOffset;
            NetworkObject instance = Instantiate(prefab, spawnPosition, Quaternion.identity);

            instance.Spawn();
            if (!instance.IsSpawned)
            {
                Destroy(instance.gameObject);
                return false;
            }
            spawnRegistry.Register(state.Room.RoomId, instance);
            state.SpawnedItems.Add(instance);
            state.SpawnedItemPrefabs.Add(instance, prefab);
            state.ItemSpawnPhases[instance] = state.CurrentSpawnPhase;
            Debug.Log(
    $"[ITEM SPAWN] Room={state.Room.RoomId} | " +
    $"Item={prefab.name} | " +
    $"Current={state.SpawnedItems.Count}"
);
            return true;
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
                if (item == null)
                    continue;

                if (spawnRegistry != null)
                {
                    spawnRegistry.Unregister(roomId, item);
                }

                if (item.IsSpawned)
                {
                    item.Despawn(true);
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

            if (state.Room == null || sessionManager == null || NetworkManager.Singleton == null)
                return positions;

            foreach (RoomPlayer player in state.Room.Players.Values)
            {
                if (player == null) continue;
                if (player.PlayerObject == null || !player.PlayerObject.IsSpawned) continue;
                NetworkPlayerState playerState = player.PlayerObject.GetComponent<NetworkPlayerState>();

                if (playerState == null || !playerState.IsAlive.Value)
                {
                    continue;
                }
                positions.Add(player.PlayerObject.transform.position);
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
        private void HandlePlayersSpawned(GameRoom room)
        {
            if (room == null ||
                room.RoomState != RoomState.IN_MATCH)
            {
                return;
            }

            StartRoomSpawn(room);
        }
        private bool IsItemPendingPickup(
    RoomItemSpawnState state,
    NetworkObject item)
        {
            if (state.Room == null || sessionManager == null)
                return true;

            foreach (RoomPlayer player in state.Room.Players.Values)
            {
                if (player == null)
                    continue;

                if (player.PlayerObject == null ||
                    !player.PlayerObject.IsSpawned)
                {
                    continue;
                }

                NetworkPlayerPickupController controller =
                    player.PlayerObject
                        .GetComponent<NetworkPlayerPickupController>();

                if (controller != null &&
                    controller.IsItemPickupPending(item))
                {
                    return true;
                }
            }

            return false;
        }
        private bool CanMigrateItem(
    RoomItemSpawnState state,
    NetworkObject item,
    SpawnRegion primaryRegion,
    IReadOnlyList<Vector3> playerPositions)
        {
            if (item == null || !item.IsSpawned)
                return false;

            if (primaryRegion == null)
                return false;

            // Item đã nằm trong Primary Hotspot.
            if (primaryRegion.ContainsPosition(
                item.transform.position))
            {
                return false;
            }

            // Item phải thuộc hệ thống Spawn.
            if (!state.SpawnedItemPrefabs.TryGetValue(
                item, out NetworkObject prefab) ||
                prefab == null)
            {
                return false;
            }

            // Kiểm tra loại tài nguyên.
            ItemSpawnDefinition definition =
                itemDefinitions.Find(
                    x => x != null && x.prefab == prefab);

            if (definition == null)
                return false;

            if (definition.resourceType == SpawnResourceType.Item)
            {
                if (!primaryRegion.AllowItem)
                    return false;
            }
            else if (definition.resourceType == SpawnResourceType.Buff)
            {
                if (!primaryRegion.AllowBuff)
                    return false;
            }
            else
            {
                return false;
            }

            // Player đang thực hiện Pickup.
            if (IsItemPendingPickup(state, item))
                return false;

            // Item nằm gần Player.
            if (ResourceMigrationPolicy.IsNearPlayer(
                item.transform.position,
                playerPositions,
                migrationProtectionRadius))
            {
                return false;
            }

            return true;
        }
        private void TryMigrateItems(RoomItemSpawnState state)
        {
            if (!enableItemMigration ||
                state == null ||
                !state.IsRunning ||
                state.Room == null ||
                state.Room.RoomState != RoomState.IN_MATCH)
            {
                return;
            }

            if (hotspotController == null ||
                regionPositionSampler == null ||
                spawnRegistry == null ||
                itemDefinitions == null ||
                NetworkManager.Singleton == null ||
                !NetworkManager.Singleton.IsServer)
            {
                return;
            }

            if (!hotspotController.CanStartMigration(migrationDelay))
                return;

            double serverTime =
                NetworkManager.Singleton.ServerTime.Time;

            if (serverTime < state.NextMigrationTime)
                return;

            state.NextMigrationTime =
                serverTime + migrationCheckInterval;

            SpawnRegion primaryRegion =
                hotspotController.CurrentHotspot;

            if (primaryRegion == null)
                return;

            List<Vector3> playerPositions =
                GetPlayerPositions(state);

            if (playerPositions.Count == 0)
                return;

            CleanupDestroyedItems(state);

            int totalItems = 0;
            int primaryItems = 0;

            List<NetworkObject> candidates = new();

            foreach (NetworkObject item in state.SpawnedItems)
            {
                if (item == null || !item.IsSpawned)
                    continue;

                totalItems++;

                if (primaryRegion.ContainsPosition(
                    item.transform.position))
                {
                    primaryItems++;
                    continue;
                }

                if (CanMigrateItem(
                    state,
                    item,
                    primaryRegion,
                    playerPositions))
                {
                    candidates.Add(item);
                }
            }

            int targetCount =
                ResourceMigrationPolicy.GetTargetCount(
                    totalItems,
                    migrationTargetRatio);

            int missing = targetCount - primaryItems;

            if (missing <= 0 || candidates.Count == 0)
                return;

            int migrationCount = Mathf.Min(
                missing,
                maxMigrationPerTick);

            int migrated = 0;

            foreach (NetworkObject item in candidates)
            {
                if (migrated >= migrationCount)
                    break;

                if (!CanMigrateItem(
                    state,
                    item,
                    primaryRegion,
                    playerPositions))
                {
                    continue;
                }

                if (!state.SpawnedItemPrefabs.TryGetValue(
                    item, out NetworkObject prefab) ||
                    prefab == null)
                {
                    continue;
                }

                if (!regionPositionSampler.TrySamplePosition(
                    state.Room.RoomId,
                    primaryRegion,
                    playerPositions,
                    out Vector3 groundPosition))
                {
                    continue;
                }

                Vector3 newPosition =
                    groundPosition +
                    Vector3.up * itemSpawnHeightOffset;

                if (!primaryRegion.ContainsPosition(newPosition))
                    continue;

                if (!spawnRegistry.IsPositionAvailable(
                    state.Room.RoomId,
                    newPosition))
                {
                    continue;
                }

                if (!CanMigrateItem(
                    state,
                    item,
                    primaryRegion,
                    playerPositions))
                {
                    continue;
                }

                Vector3 oldPosition = item.transform.position;
                string itemName = prefab.name;

                // Spawn lại đúng Prefab cũ.
                bool success = SpawnItem(
                    state,
                    prefab,
                    groundPosition);

                if (!success)
                    continue;

                // Xóa dữ liệu Item cũ.
                state.SpawnedItems.Remove(item);
                state.SpawnedItemPrefabs.Remove(item);
                state.ItemSpawnPhases.Remove(item);

                spawnRegistry.Unregister(
                    state.Room.RoomId,
                    item);

                if (item != null && item.IsSpawned)
                {
                    item.Despawn(true);
                }

                migrated++;

                Debug.Log(
                    $"[ITEM MIGRATION] " +
                    $"Room={state.Room.RoomId} | " +
                    $"Phase={hotspotController.CurrentPhase} | " +
                    $"Item={itemName} | " +
                    $"From={oldPosition} | " +
                    $"To={newPosition} | " +
                    $"Region={primaryRegion.RegionName}"
                );
            }

            if (migrated > 0)
            {
                Debug.Log(
                    $"[ITEM MIGRATION SUMMARY] " +
                    $"Room={state.Room.RoomId} | " +
                    $"Migrated={migrated} | " +
                    $"Primary={primaryItems + migrated}/{totalItems} | " +
                    $"Target={targetCount}"
                );
            }
        }
    }
}
