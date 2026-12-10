using System.Collections;
using System.Collections.Generic;
using TrollArena.Server.Gameplay;
using TrollArena.Server.Item;
using TrollArena.Server.Room;
using TrollArena.Server.Spawn;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class ScoringGiftSpawnSystem : MonoBehaviour
    {
        public void ShowRoomToClient(string roomId, ulong clientId)
        {
            if (!roomSpawnStates.TryGetValue(roomId, out RoomGiftSpawnState state) ||
                NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer ||
                !NetworkManager.Singleton.ConnectedClients.ContainsKey(clientId)) return;
            foreach (NetworkScoringGift gift in new List<NetworkScoringGift>(state.ActiveGifts.Values))
                if (gift != null && gift.IsSpawned && !gift.NetworkObject.IsNetworkVisibleTo(clientId))
                    gift.NetworkObject.NetworkShow(clientId);
        }
        private sealed class RoomGiftSpawnState
        {
            public GameRoom Room;
            public Coroutine SpawnRoutine;
            public bool IsRunning;

            public int CurrentSpawnPhase;
            public int SpecialSpawnCount;
            public int PendingSpecialSpawns;
            public double NextMigrationTime;

            public readonly Dictionary<int, NetworkScoringGift> ActiveGifts = new();
            public readonly Dictionary<int, int> GiftSpawnPhases = new();
            public readonly HashSet<int> DroppedGiftIds = new();
        }
        private readonly Dictionary<string, RoomGiftSpawnState> roomSpawnStates = new();
        private readonly Dictionary<int, string> giftRoomIds = new();
        [SerializeField] private RoomManager roomManager;
        [SerializeField] private List<NetworkObject> giftPrefabs;

        [Header("Spawn Settings")]
        [SerializeField] private int maxGiftsOnMap = 4;
        [SerializeField] private float respawnCheckInterval = 5f;
        [SerializeField] private ScoringGiftData[] ScoringGiftDatas;
        private int nextGiftInstanceId = 1;

        private readonly List<ScoringGiftType> typeList = new();

        private int nextGiftType;
        [SerializeField] private ServerMapController serverMapController;
        [Header("Adaptive Spawn Dependencies")]
        [SerializeField] private PlayerSessionManager sessionManager;
        [SerializeField] private GiftScoreSystem scoreSystem;
        [SerializeField] private PlayerCarrySystem carrySystem;
        [SerializeField] private ScoringGiftCatalog catalog;
        [SerializeField] private DynamicGiftPositionSampler positionSampler;
        [SerializeField] private SpawnPositionRegistry spawnRegistry;
        [Header("Hotspot Spawn Dependencies")]
        [SerializeField] private ServerHotspotController hotspotController;
        [SerializeField] private WeightedRegionSelector regionSelector;
        [SerializeField] private RegionSpawnPositionSampler regionPositionSampler;
        [SerializeField] private AdaptiveGiftSelector adaptiveSelector;
        [SerializeField] private PlayerSpawnSystem playerSpawnSystem;
        [Header("Dynamic Gift Settings")]
        [SerializeField] private float dynamicGiftHeightOffset = 0.3f;
        [Header("Gift Migration Settings")]
        [SerializeField] private bool enableGiftMigration = true;

        [SerializeField, Min(0f)]
        private float migrationDelay = 10f;

        [SerializeField, Min(0.1f)]
        private float migrationCheckInterval = 5f;

        [SerializeField, Min(0f)]
        private float migrationProtectionRadius = 10f;

        [SerializeField, Range(0f, 1f)]
        private float migrationTargetRatio = 0.7f;

        [SerializeField, Min(1)]
        private int maxMigrationPerTick = 2;

        [SerializeField]
        private GiftPickupSystem giftPickupSystem;
        [Header("Gift Type Spawn Weights")]
        [SerializeField, Min(0f)]
        private float commonSpawnWeight = 90f;

        [SerializeField, Min(0f)]
        private float specialSpawnWeight = 10f;


        [Header("Three Phase Gift Anchors")]
        [SerializeField] private Transform[] villageGiftAnchors;
        [SerializeField] private Transform[] lakeGiftAnchors;
        [SerializeField] private Transform caveSpecialGiftAnchor;

        [Header("Special Gift Events")]
        [SerializeField] private float specialAnchorMinDistance = 1f;

        private void OnEnable()
        {
            typeList.Clear();

            typeList.Add(ScoringGiftType.COMMON);
            typeList.Add(ScoringGiftType.SPECIAL);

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
            foreach (string roomId in new List<string>(roomSpawnStates.Keys))
            {
                StopRoomSpawning(roomId, true);
            }

            typeList.Clear();
            nextGiftType = 0;
        }

        private void HandleRoomStateChanged(GameRoom room)
        {
            if (room == null)
                return;

            switch (room.RoomState)
            {
                //case RoomState.IN_MATCH:
                //    StartRoomSpawning(room);
                //    break;

                case RoomState.ENDED:
                case RoomState.LOBBY:
                    StopRoomSpawning(room.RoomId, true);
                    break;
            }
        }

        private void StartRoomSpawning(GameRoom room)
        {
            if (room == null || room.RoomState != RoomState.IN_MATCH || roomSpawnStates.ContainsKey(room.RoomId)) return;

            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;

            if (giftPrefabs == null || giftPrefabs.Count != typeList.Count)
            {
                Debug.LogError(
                    $"[GIFT SPAWN] Expected {typeList.Count} gift prefabs."
                );
                return;
            }

            for (int i = 0; i < giftPrefabs.Count; i++)
            {
                if (giftPrefabs[i] == null ||
                    giftPrefabs[i].GetComponent<NetworkScoringGift>() == null)
                {
                    Debug.LogError(
                        $"[GIFT SPAWN] Invalid prefab at index {i}."
                    );
                    return;
                }
            }


            if (catalog == null || sessionManager == null || scoreSystem == null || carrySystem == null)
            {
                Debug.LogError(
                    "[GIFT SPAWN] Missing spawn dependencies."
                );
                return;
            }

            MapGiftSpawnPoints giftSpawns = GetActiveGiftSpawns(room);

            if (giftSpawns == null ||
                giftSpawns.VillageGiftAnchors == null ||
                giftSpawns.VillageGiftAnchors.Length == 0 ||
                giftSpawns.LakeGiftAnchors == null ||
                giftSpawns.LakeGiftAnchors.Length == 0 ||
                giftSpawns.CaveSpecialGiftAnchor == null)
            {
                Debug.LogError(
                    $"[GIFT SPAWN] Invalid Gift Anchors for {room.SelectedMapId}"
                );
                return;
            }
            if (hotspotController == null ||!hotspotController.IsRunning || regionSelector == null || regionPositionSampler == null || spawnRegistry == null)
            {
                Debug.LogError(
                    "[GIFT SPAWN] Missing Hotspot dependencies."
                );

                return;
            }
            RoomGiftSpawnState state = new RoomGiftSpawnState
            {
                Room = room,
                IsRunning = true,
                CurrentSpawnPhase = 0,
                SpecialSpawnCount = 0,
                PendingSpecialSpawns = 0
            };

            roomSpawnStates.Add(room.RoomId, state);

            RefreshSpawnPhase(state);
            SpawnMissingGifts(state);
            TrySpawnPendingSpecialGifts(state);

            state.SpawnRoutine = StartCoroutine(SpawnRoutine(state));

            Debug.Log($"[GIFT SPAWN] Started Room={room.RoomId}");
        }


        private IEnumerator SpawnRoutine(RoomGiftSpawnState state)
        {
            while (state.IsRunning)
            {
                yield return new WaitForSeconds(respawnCheckInterval);

                if (!state.IsRunning)
                    yield break;

                CleanupInvalidGifts(state);
                RefreshSpawnPhase(state);
                TrySpawnPendingSpecialGifts(state);
                SpawnMissingGifts(state, 1);
                TryMigrateCommonGifts(state);
            }
        }


        private void SpawnMissingGifts(
            RoomGiftSpawnState state,
            int maxSpawnPerCall = int.MaxValue)
        {
            if (state == null || !state.IsRunning || state.Room == null || state.Room.RoomState != RoomState.IN_MATCH) return;
            if (sessionManager == null || catalog == null || hotspotController == null || !hotspotController.IsRunning || regionSelector == null || regionPositionSampler == null || spawnRegistry == null)
            {
                return;
            }
            CleanupInvalidGifts(state);
            MapSpawnRegions mapRegions =
        hotspotController.ActiveRegions;

            SpawnRegion primaryRegion =
                hotspotController.CurrentHotspot;

            SpawnRegion secondaryRegion =
                hotspotController.SecondaryHotspot;

            if (mapRegions == null || primaryRegion == null)
                return;
            int commonCount = 0;

            foreach (NetworkScoringGift gift in state.ActiveGifts.Values)
            {
                if (gift == null ||
                    !gift.IsSpawned ||
                    gift.GiftType.Value != ScoringGiftType.COMMON)
                {
                    continue;
                }

                commonCount++;
            }

            int playerCount = state.Room.Players.Count;

            int maxCommon =
                GetMaxGiftsForPlayerCount(playerCount);

            int missing = maxCommon - commonCount;

            int spawnCount =
                Mathf.Min(missing, maxSpawnPerCall);

            if (spawnCount <= 0)
                return;

            List<Vector3> playerPositions =
                GetPlayerPositions(state);

            if (playerPositions.Count == 0)
                return;

            for (int i = 0; i < spawnCount; i++)
            {
                // Bước 1: Chọn Region theo trọng số.
                if (!regionSelector.TrySelectRegion(
                    mapRegions,
                    primaryRegion,
                    secondaryRegion,
                    SpawnResourceType.Gift,
                    out SpawnRegion selectedRegion))
                {
                    Debug.LogWarning(
                        "[GIFT SPAWN] Cannot select region."
                    );

                    break;
                }

                // Bước 2: Tìm vị trí hợp lệ trong Region.
                if (!regionPositionSampler.TrySamplePosition(
                    state.Room.RoomId,
                    selectedRegion,
                    playerPositions,
                    out Vector3 spawnPosition))
                {
                    Debug.LogWarning(
                        $"[GIFT SPAWN] No valid position | " +
                        $"Region={selectedRegion.RegionName}"
                    );

                    continue;
                }

                spawnPosition += Vector3.up * dynamicGiftHeightOffset;

                if (!spawnRegistry.IsPositionAvailable(
                    state.Room.RoomId,
                    spawnPosition))
                {
                    continue;
                }
                if (!SpawnGift(state, spawnPosition, ScoringGiftType.COMMON))
                {
                    continue;
                }

                Debug.Log(
                    $"[DYNAMIC GIFT] " +
                    $"Room={state.Room.RoomId} | " +
                    $"Phase={hotspotController.CurrentPhase} | " +
                    $"Region={selectedRegion.RegionName} | " +
                    $"Position={spawnPosition}"
                );
            }
        }


        private void TrySpawnPendingSpecialGifts(RoomGiftSpawnState state)
        {
            if (!state.IsRunning ||
                state.Room == null ||
                state.PendingSpecialSpawns <= 0 ||
                state.SpecialSpawnCount >= 2)
            {
                return;
            }

            MapGiftSpawnPoints giftSpawns =
                GetActiveGiftSpawns(state.Room);

            if (giftSpawns == null ||
                giftSpawns.CaveSpecialGiftAnchor == null)
            {
                return;
            }

            Vector3 specialPosition =
                giftSpawns.CaveSpecialGiftAnchor.position;

            //Vector3 specialPosition = caveSpecialGiftAnchor.position;

            // Không Spawn nếu Anchor đang bị Gift chiếm.
            foreach (NetworkScoringGift gift in state.ActiveGifts.Values)
            {
                if (gift == null || !gift.IsSpawned)
                    continue;

                float distance = Vector3.Distance(
                    gift.transform.position,
                    specialPosition
                );

                if (distance < specialAnchorMinDistance)
                    return;
            }

            // Kiểm tra thêm registry nếu có.
            if (spawnRegistry != null)
            {
                List<Vector3> candidates = new()
        {
            specialPosition
        };

                if (spawnRegistry.FilterAvailablePositions(state.Room.RoomId, candidates).Count == 0)
                {
                    return;
                }
            }

            if (!SpawnGift(state, specialPosition, ScoringGiftType.SPECIAL))
            {
                return;
            }

            state.SpecialSpawnCount++;
            state.PendingSpecialSpawns--;

            Debug.Log(
    $"[SPECIAL GIFT] Room={state.Room.RoomId} | " +
    $"Spawned {state.SpecialSpawnCount}/2 at {specialPosition}"
);
        }


        private bool SpawnGift(RoomGiftSpawnState state, Vector3 spawnPosition, ScoringGiftType giftType)
        {
            if (state == null || !state.IsRunning || state.Room == null) return false;
            NetworkObject prefab = GetGiftPrefab(giftType);

            if (prefab == null) return false;

            // Map anchors already include their authored surface clearance.
            // Adding another metre here makes Winter gifts float twice as high.

            NetworkObject giftObject = Instantiate(
                prefab,
                spawnPosition,
                Quaternion.identity
            );

            NetworkScoringGift gift = giftObject.GetComponent<NetworkScoringGift>();

            if (gift == null)
            {
                Debug.LogError(
                    $"[GIFT SPAWN] NetworkScoringGift missing on {prefab.name}"
                );

                Destroy(giftObject.gameObject);
                return false;
            }

            int giftInstanceId = nextGiftInstanceId++;

            gift.GiftInstanceId.Value = giftInstanceId;
            gift.GiftType.Value = giftType;

            if (!catalog.TryGetGiftData(giftType, out ScoringGiftData data))
            {
                Destroy(giftObject.gameObject);
                return false;
            }

            gift.Weight.Value = data.Weight;

            giftObject.Spawn();
            if (spawnRegistry != null)
            {
                spawnRegistry.Register(state.Room.RoomId, giftObject);
            }
            state.ActiveGifts.Add(giftInstanceId, gift);
            giftRoomIds.Add(giftInstanceId, state.Room.RoomId);
            if (giftType == ScoringGiftType.COMMON)
            {
                state.GiftSpawnPhases[giftInstanceId] = state.CurrentSpawnPhase;
            }
            Debug.Log(
    $"[GIFT SPAWN] Room={state.Room.RoomId} | " +
    $"Id={giftInstanceId} | " +
    $"Type={giftType} | " +
    $"Prefab={prefab.name} | " +
    $"Current={state.ActiveGifts.Count}/" +
    $"{GetMaxGiftsForPlayerCount(state.Room.Players.Count)}"
);
            return true;
        }

        private void CleanupInvalidGifts(RoomGiftSpawnState state)
        {
            List<int> invalidIds = new();

            foreach (var pair in state.ActiveGifts)
            {
                if (pair.Value == null || !pair.Value.IsSpawned)
                {
                    invalidIds.Add(pair.Key);
                }
            }

            foreach (int id in invalidIds)
            {
                state.ActiveGifts.Remove(id);
                state.GiftSpawnPhases.Remove(id);
                state.DroppedGiftIds.Remove(id);
                giftRoomIds.Remove(id);
            }
        }

        private void StopRoomSpawning(string roomId, bool despawnRemainingGifts)
        {
            if (!roomSpawnStates.TryGetValue(roomId, out RoomGiftSpawnState state)) return;
            state.IsRunning = false;

            if (state.SpawnRoutine != null)
            {
                StopCoroutine(state.SpawnRoutine);
                state.SpawnRoutine = null;
            }

            if (despawnRemainingGifts)
            {
                foreach (NetworkScoringGift gift in state.ActiveGifts.Values)
                {
                    if (gift == null) continue;
                    NetworkObject networkObject = gift.NetworkObject;
                    if (spawnRegistry != null && networkObject != null)
                    {
                        spawnRegistry.Unregister(roomId, networkObject);
                    }

                    if (networkObject != null && networkObject.IsSpawned)
                    {
                        networkObject.Despawn(true);
                    }
                }
            }

            state.CurrentSpawnPhase = 0;
            state.SpecialSpawnCount = 0;
            state.PendingSpecialSpawns = 0;
            foreach (int giftId in state.ActiveGifts.Keys)
            {
                giftRoomIds.Remove(giftId);
            }
            state.ActiveGifts.Clear();
            state.GiftSpawnPhases.Clear();
            state.DroppedGiftIds.Clear();
            roomSpawnStates.Remove(roomId);
            Debug.Log(
    $"[GIFT SPAWN] Stopped Room={roomId} | " +
    $"Active Rooms={roomSpawnStates.Count}"
);
        }

        public bool TryGetActiveGift(
            int giftInstanceId,
            out NetworkScoringGift networkScoringGift)
        {
            networkScoringGift = null;

            if (giftInstanceId <= 0)
                return false;

            if (!giftRoomIds.TryGetValue(giftInstanceId, out string roomId))
                return false;

            if (!roomSpawnStates.TryGetValue(roomId, out RoomGiftSpawnState state))
                return false;

            if (!state.ActiveGifts.TryGetValue(giftInstanceId, out networkScoringGift))
                return false;

            return networkScoringGift != null && networkScoringGift.IsSpawned;
        }
        public bool IsGiftInRoom(int giftInstanceId, string roomId)
        {
            return !string.IsNullOrEmpty(roomId) &&
                   giftRoomIds.TryGetValue(giftInstanceId, out string giftRoomId) &&
                   giftRoomId == roomId;
        }
        public bool RemoveActiveGift(
            int giftInstanceId)
        {
            if (giftInstanceId <= 0)
                return false;

            if (!giftRoomIds.TryGetValue(giftInstanceId, out string roomId))
                return false;

            if (!roomSpawnStates.TryGetValue(roomId, out RoomGiftSpawnState state))
                return false;

            if (!state.ActiveGifts.Remove(giftInstanceId))
                return false;

            state.GiftSpawnPhases.Remove(giftInstanceId);
            state.DroppedGiftIds.Remove(giftInstanceId);
            giftRoomIds.Remove(giftInstanceId);

            return true;
        }

        public bool TrySpawnDroppedGift(
            string roomId,
            CarriedGift carriedGift,
            Vector3 position)
        {
            if (string.IsNullOrEmpty(roomId) || carriedGift == null)
                return false;

            if (!roomSpawnStates.TryGetValue(roomId, out RoomGiftSpawnState state))
                return false;

            if (!state.IsRunning || state.Room == null)
                return false;

            if (state.Room.RoomState != RoomState.IN_MATCH)
                return false;

            NetworkObject prefab = GetGiftPrefab(carriedGift.GiftType);

            if (prefab == null)
                return false;

            NetworkObject giftObject = Instantiate(
                prefab,
                position,
                Quaternion.identity
            );

            NetworkScoringGift gift = giftObject.GetComponent<NetworkScoringGift>();

            if (gift == null)
            {
                Debug.LogError(
                    $"[GIFT DROP] NetworkScoringGift missing on {prefab.name}"
                );

                Destroy(giftObject.gameObject);
                return false;
            }

            int newId = nextGiftInstanceId++;

            gift.GiftInstanceId.Value = newId;
            gift.GiftType.Value = carriedGift.GiftType;
            gift.Weight.Value = carriedGift.Weight;

            giftObject.Spawn();

            state.ActiveGifts.Add(newId, gift);
            giftRoomIds.Add(newId, roomId);
            state.DroppedGiftIds.Add(newId);
            if (gift.GiftType.Value == ScoringGiftType.COMMON)
            {
                state.GiftSpawnPhases[newId] = state.CurrentSpawnPhase;
            }

            if (spawnRegistry != null)
            {
                spawnRegistry.Register(roomId, giftObject);
            }
            Debug.Log(
    $"[GIFT DROP] Room={roomId} | " +
    $"Id={newId} | " +
    $"Type={gift.GiftType.Value} | " +
    $"Prefab={prefab.name}"
);

            return true;
        }

        private NetworkObject GetGiftPrefab(ScoringGiftType giftType)
        {
            int index = typeList.IndexOf(giftType);

            if (index < 0 ||
                giftPrefabs == null ||
                index >= giftPrefabs.Count)
            {
                Debug.LogError(
                    $"[GIFT SPAWN] No prefab for type {giftType}"
                );
                return null;
            }

            return giftPrefabs[index];
        }

        private void HandleRoomRemoved(GameRoom room)
        {
            if (room == null) return;

            StopRoomSpawning(room.RoomId, true);
        }
        public List<NetworkScoringGift> GetActiveGifts()
        {
            List<NetworkScoringGift> gifts = new();

            foreach (RoomGiftSpawnState state in roomSpawnStates.Values)
            {
                foreach (NetworkScoringGift gift in state.ActiveGifts.Values)
                {
                    if (gift != null && gift.IsSpawned)
                    {
                        gifts.Add(gift);
                    }
                }
            }

            return gifts;
        }
        public List<NetworkScoringGift> GetActiveGifts(string roomId)
        {
            List<NetworkScoringGift> gifts = new();

            if (string.IsNullOrEmpty(roomId))
                return gifts;

            if (!roomSpawnStates.TryGetValue(roomId, out RoomGiftSpawnState state))
                return gifts;

            foreach (NetworkScoringGift gift in state.ActiveGifts.Values)
            {
                if (gift != null && gift.IsSpawned)
                {
                    gifts.Add(gift);
                }
            }

            return gifts;
        }
        private int GetMaxGiftsForPlayerCount(int playerCount)
        {
            return playerCount switch
            {
                2 => 4,
                3 => 6,
                4 => 8,
                _ => 4
            };
        }

        private Transform[] GetCommonAnchorsForPhase(RoomGiftSpawnState state)
        {
            MapGiftSpawnPoints giftSpawns =
                GetActiveGiftSpawns(state.Room);

            if (giftSpawns == null)
                return null;

            return state.CurrentSpawnPhase switch
            {
                1 => giftSpawns.VillageGiftAnchors,
                2 => giftSpawns.LakeGiftAnchors,
                _ => null
            };
        }

        private List<Vector3> GetAvailableAnchorPositions(
            Transform[] anchors,
            IReadOnlyList<Vector3> existingPositions)
        {
            List<Vector3> available = new();

            if (anchors == null)
                return available;

            foreach (Transform anchor in anchors)
            {
                if (anchor == null)
                    continue;

                bool occupied = false;

                foreach (Vector3 existing in existingPositions)
                {
                    if (Vector3.Distance(
                        anchor.position, existing) < specialAnchorMinDistance)
                    {
                        occupied = true;
                        break;
                    }
                }

                if (!occupied)
                    available.Add(anchor.position);
            }

            return available;
        }

        private int ResolveSpawnPhase(RoomGiftSpawnState state)
        {
            if (state.Room == null || hotspotController == null || !hotspotController.IsRunning)
            {
                return 0;
            }

            return hotspotController.CurrentPhase;
        }

        private void RefreshSpawnPhase(RoomGiftSpawnState state)
        {
            if (state == null || !state.IsRunning || state.Room == null)
                return;

            int newPhase = ResolveSpawnPhase(state);

            if (newPhase == state.CurrentSpawnPhase)
                return;

            int oldPhase = state.CurrentSpawnPhase;

            if (oldPhase < 2 && newPhase >= 2)
                state.PendingSpecialSpawns++;

            if (oldPhase < 3 && newPhase >= 3)
                state.PendingSpecialSpawns++;

            state.CurrentSpawnPhase = newPhase;

            if (oldPhase != 2 && newPhase == 2)
            {
                SpawnMissingGifts(state);
            }

            double elapsed =
                NetworkManager.Singleton.ServerTime.Time
                - state.Room.MatchStartTime;

            Debug.Log(
                $"[GIFT PHASE] Room={state.Room.RoomId} | " +
                $"{oldPhase} -> {newPhase} | " +
                $"Elapsed={elapsed:F1}s | " +
                $"PendingSpecial={state.PendingSpecialSpawns} | " +
                $"ActiveGifts={state.ActiveGifts.Count}"
            );
        }

        private MapGiftSpawnPoints GetActiveGiftSpawns(GameRoom room)
        {
            if (room == null || serverMapController == null || !serverMapController.IsMapReady)
                return null;

            if (serverMapController.ActiveMapId != room.SelectedMapId)
            {
                Debug.LogError(
                    $"[GIFT SPAWN] Map mismatch. " +
                    $"Room={room.SelectedMapId}, " +
                    $"Active={serverMapController.ActiveMapId}"
                );
                return null;
            }

            return serverMapController.ActiveGiftSpawnPoints;
        }
        private void HandlePlayersSpawned(GameRoom room)
        {
            if (room == null || room.RoomState != RoomState.IN_MATCH)
                return;

            StartRoomSpawning(room);
        }
        private List<Vector3> GetPlayerPositions(
    RoomGiftSpawnState state)
        {
            List<Vector3> positions = new();

            if (state.Room == null ||
                sessionManager == null ||
                NetworkManager.Singleton == null)
            {
                return positions;
            }

            foreach (RoomPlayer player in state.Room.Players.Values)
            {
                if (player == null)
                    continue;

                if (player.PlayerObject == null ||
                    !player.PlayerObject.IsSpawned)
                {
                    continue;
                }

                NetworkPlayerState playerState =
                    player.PlayerObject
                        .GetComponent<NetworkPlayerState>();

                if (playerState == null ||
                    !playerState.IsAlive.Value)
                {
                    continue;
                }

                positions.Add(
                    player.PlayerObject.transform.position
                );
            }

            return positions;
        }
        private bool IsGiftPendingPickup(
    RoomGiftSpawnState state,
    int giftInstanceId)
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
                    controller.IsGiftPickupPending(giftInstanceId))
                {
                    return true;
                }
            }

            return false;
        }
        private bool CanMigrateGift(
    RoomGiftSpawnState state,
    NetworkScoringGift gift,
    SpawnRegion primaryRegion,
    IReadOnlyList<Vector3> playerPositions)
        {
            if (gift == null || !gift.IsSpawned)
                return false;

            if (gift.GiftType.Value != ScoringGiftType.COMMON)
                return false;

            int giftId = gift.GiftInstanceId.Value;

            if (state.DroppedGiftIds.Contains(giftId))
                return false;

            if (primaryRegion.ContainsPosition(gift.transform.position))
                return false;

            if (ServerMagnetSystem.IsGiftClaimed(giftId))
                return false;

            if (giftPickupSystem == null ||
                giftPickupSystem.IsGiftPickupBusy(giftId))
                return false;

            if (IsGiftPendingPickup(state, giftId))
                return false;

            if (ResourceMigrationPolicy.IsNearPlayer(
                gift.transform.position,
                playerPositions,
                migrationProtectionRadius))
            {
                return false;
            }

            return true;
        }
        private void TryMigrateCommonGifts(RoomGiftSpawnState state)
        {
            if (!enableGiftMigration ||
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
                giftPickupSystem == null ||
                catalog == null ||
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

            if (primaryRegion == null ||
                !primaryRegion.AllowGift)
            {
                return;
            }

            List<Vector3> playerPositions =
                GetPlayerPositions(state);

            if (playerPositions.Count == 0)
                return;

            CleanupInvalidGifts(state);

            int totalCommon = 0;
            int primaryCommon = 0;

            List<NetworkScoringGift> candidates = new();

            foreach (NetworkScoringGift gift in state.ActiveGifts.Values)
            {
                if (gift == null ||
                    !gift.IsSpawned ||
                    gift.GiftType.Value != ScoringGiftType.COMMON)
                {
                    continue;
                }

                int giftId = gift.GiftInstanceId.Value;

                if (state.DroppedGiftIds.Contains(giftId))
                    continue;

                totalCommon++;

                if (primaryRegion.ContainsPosition(
                    gift.transform.position))
                {
                    primaryCommon++;
                    continue;
                }

                if (CanMigrateGift(
                    state,
                    gift,
                    primaryRegion,
                    playerPositions))
                {
                    candidates.Add(gift);
                }
            }

            int targetCount =
                ResourceMigrationPolicy.GetTargetCount(
                    totalCommon,
                    migrationTargetRatio);

            int missing = targetCount - primaryCommon;

            if (missing <= 0 || candidates.Count == 0)
                return;

            int migrationCount = Mathf.Min(
                missing,
                maxMigrationPerTick);

            int migrated = 0;

            foreach (NetworkScoringGift gift in candidates)
            {
                if (migrated >= migrationCount)
                    break;

                if (!CanMigrateGift(
                    state,
                    gift,
                    primaryRegion,
                    playerPositions))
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
                    Vector3.up * dynamicGiftHeightOffset;

                if (!primaryRegion.ContainsPosition(newPosition))
                    continue;

                if (!spawnRegistry.IsPositionAvailable(
                    state.Room.RoomId,
                    newPosition))
                {
                    continue;
                }

                int oldGiftId = gift.GiftInstanceId.Value;
                Vector3 oldPosition = gift.transform.position;

                NetworkObject oldObject = gift.NetworkObject;

                if (!state.ActiveGifts.TryGetValue(
                    oldGiftId, out NetworkScoringGift activeGift) ||
                    activeGift != gift)
                {
                    continue;
                }

                if (!CanMigrateGift(
                    state,
                    gift,
                    primaryRegion,
                    playerPositions))
                {
                    continue;
                }

                // Spawn Gift mới trước.
                // Nếu thất bại thì giữ nguyên Gift cũ.
                bool success = SpawnGift(
                    state,
                    newPosition,
                    ScoringGiftType.COMMON);

                if (!success)
                    continue;

                // Xóa dữ liệu Gift cũ.
                RemoveActiveGift(oldGiftId);

                spawnRegistry.Unregister(
                    state.Room.RoomId,
                    oldObject);

                if (oldObject != null && oldObject.IsSpawned)
                {
                    oldObject.Despawn(true);
                }

                migrated++;

                Debug.Log(
                    $"[GIFT MIGRATION] " +
                    $"Room={state.Room.RoomId} | " +
                    $"Phase={hotspotController.CurrentPhase} | " +
                    $"OldGift={oldGiftId} | " +
                    $"From={oldPosition} | " +
                    $"To={newPosition} | " +
                    $"Region={primaryRegion.RegionName}"
                );
            }

            if (migrated > 0)
            {
                Debug.Log(
                    $"[GIFT MIGRATION SUMMARY] " +
                    $"Room={state.Room.RoomId} | " +
                    $"Migrated={migrated} | " +
                    $"Primary={primaryCommon + migrated}/{totalCommon} | " +
                    $"Target={targetCount}"
                );
            }
        }
    }


}
