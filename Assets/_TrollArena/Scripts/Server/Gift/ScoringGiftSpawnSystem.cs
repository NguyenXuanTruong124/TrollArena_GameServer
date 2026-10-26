using System.Collections;
using System.Collections.Generic;
using TrollArena.Server.Room;
using TrollArena.Server.Spawn;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class ScoringGiftSpawnSystem : MonoBehaviour
    {
        [SerializeField] private RoomManager roomManager;
        [SerializeField] private List<NetworkObject> giftPrefabs;

        [Header("Spawn Settings")]
        [SerializeField] private int maxGiftsOnMap = 4;
        [SerializeField] private float respawnCheckInterval = 5f;
        [SerializeField] private ScoringGiftData[] ScoringGiftDatas;

        private Dictionary<int, NetworkScoringGift> activeGifts;
        private readonly Dictionary<int, int> giftSpawnPhases = new();
        private int nextGiftInstanceId = 1;

        private readonly List<ScoringGiftType> typeList = new();

        private int nextGiftType;

        private Coroutine spawnRoutine;
        private bool isRunning;

        [Header("Adaptive Spawn Dependencies")]
        [SerializeField] private PlayerSessionManager sessionManager;
        [SerializeField] private GiftScoreSystem scoreSystem;
        [SerializeField] private PlayerCarrySystem carrySystem;
        [SerializeField] private ScoringGiftCatalog catalog;
        [SerializeField] private DynamicGiftPositionSampler positionSampler;
        [SerializeField] private SpawnPositionRegistry spawnRegistry;

        [SerializeField] private AdaptiveGiftSelector adaptiveSelector;
        private GameRoom activeMatchRoom;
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

        private int specialSpawnCount;
        private int pendingSpecialSpawns;
        private int currentSpawnPhase;

        private void OnEnable()
        {
            activeGifts = new Dictionary<int, NetworkScoringGift>();
            typeList.Clear();

            typeList.Add(ScoringGiftType.COMMON);
            typeList.Add(ScoringGiftType.SPECIAL);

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
            }

            StopSpawning(true);

            typeList.Clear();

            activeGifts?.Clear();

            nextGiftType = 0;
            nextGiftInstanceId = 1;
        }

        private void HandleRoomStateChanged(GameRoom room)
        {
            if (room == null)
                return;

            switch (room.RoomState)
            {
                case RoomState.IN_MATCH:
                    activeMatchRoom = room;
                    StartSpawning();
                    break;

                case RoomState.ENDED:
                    if (activeMatchRoom == room)
                    {
                        StopSpawning(true);
                        activeMatchRoom = null;
                    }
                    break;
            }
        }

        private void StartSpawning()
        {
            giftSpawnPhases.Clear();
            if (isRunning) return;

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


            if (catalog == null ||
                sessionManager == null ||
                scoreSystem == null ||
                carrySystem == null)
            {
                Debug.LogError(
                    "[GIFT SPAWN] Missing spawn dependencies."
                );
                return;
            }

            if (villageGiftAnchors == null ||
                villageGiftAnchors.Length == 0 ||
                lakeGiftAnchors == null ||
                lakeGiftAnchors.Length == 0 ||
                caveSpecialGiftAnchor == null)
            {
                Debug.LogError(
                    "[GIFT SPAWN] Missing Gift Anchors."
                );
                return;
            }



            specialSpawnCount = 0;
            pendingSpecialSpawns = 0;
            currentSpawnPhase = 0;

            isRunning = true;

            RefreshSpawnPhase();
            SpawnMissingGifts();
            TrySpawnPendingSpecialGifts();


            spawnRoutine = StartCoroutine(SpawnRoutine());

            Debug.Log("[GIFT SPAWN] Started.");
        }


        private IEnumerator SpawnRoutine()
        {
            while (isRunning)
            {
                yield return new WaitForSeconds(respawnCheckInterval);

                CleanupInvalidGifts();

                RefreshSpawnPhase();

                TrySpawnPendingSpecialGifts();

                SpawnMissingGifts(1);
            }
        }


        private void SpawnMissingGifts(
            int maxSpawnPerCall = int.MaxValue)
        {
            if (!isRunning || activeMatchRoom == null)
                return;

            RefreshSpawnPhase();
            CleanupInvalidGifts();

            // Phase 3 không tạo thêm Common Gift.
            if (currentSpawnPhase != 1 &&
                currentSpawnPhase != 2)
                return;

            if (sessionManager == null || catalog == null)
                return;

            Transform[] anchors = GetCommonAnchorsForPhase();

            if (anchors == null || anchors.Length == 0)
                return;

            int commonCount = 0;

            foreach (var pair in activeGifts)
            {
                NetworkScoringGift gift = pair.Value;

                if (gift == null ||
                    !gift.IsSpawned ||
                    gift.GiftType.Value != ScoringGiftType.COMMON)
                {
                    continue;
                }

                if (giftSpawnPhases.TryGetValue(pair.Key, out int spawnPhase) &&
                    spawnPhase == currentSpawnPhase)
                {
                    commonCount++;
                }
            }

            int playerCount = activeMatchRoom.Players.Count;
            int maxCommon = GetMaxGiftsForPlayerCount(playerCount);

            int missing = maxCommon - commonCount;
            int spawnCount = Mathf.Min(missing, maxSpawnPerCall);

            if (spawnCount <= 0)
                return;

            // Chờ Player được Spawn trước khi tạo Gift.
            bool hasSpawnedPlayer = false;

            foreach (RoomPlayer player in activeMatchRoom.Players.Values)
            {
                if (player == null)
                    continue;

                if (sessionManager.TryGetSession(
                    player.ClientId, out var session) &&
                    session?.PlayerObject != null)
                {
                    hasSpawnedPlayer = true;
                    break;
                }
            }

            if (!hasSpawnedPlayer)
                return;

            for (int i = 0; i < spawnCount; i++)
            {
                List<Vector3> existingPositions = new();

                foreach (NetworkScoringGift gift in activeGifts.Values)
                {
                    if (gift != null && gift.IsSpawned)
                        existingPositions.Add(gift.transform.position);
                }

                List<Vector3> available =
                    GetAvailableAnchorPositions(
                        anchors,
                        existingPositions
                    );

                if (spawnRegistry != null)
                {
                    available =
                        spawnRegistry.FilterAvailablePositions(available);
                }

                if (available.Count == 0)
                {
                    Debug.Log(
                        "[GIFT SPAWN] No available Common anchors."
                    );
                    break;
                }

                int randomIndex = Random.Range(0, available.Count);
                Vector3 spawnPosition = available[randomIndex];

                if (!SpawnGift(
                    spawnPosition,
                    ScoringGiftType.COMMON))
                {
                    break;
                }
            }
        }


        private void TrySpawnPendingSpecialGifts()
        {
            if (!isRunning ||
                activeMatchRoom == null ||
                pendingSpecialSpawns <= 0 ||
                specialSpawnCount >= 2 ||
                caveSpecialGiftAnchor == null)
            {
                return;
            }

            Vector3 specialPosition =
                caveSpecialGiftAnchor.position;

            // Không Spawn nếu Anchor đang bị Gift chiếm.
            foreach (NetworkScoringGift gift in activeGifts.Values)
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

                if (spawnRegistry
                    .FilterAvailablePositions(candidates)
                    .Count == 0)
                {
                    return;
                }
            }

            if (!SpawnGift(
                specialPosition,
                ScoringGiftType.SPECIAL))
            {
                return;
            }

            specialSpawnCount++;
            pendingSpecialSpawns--;

            Debug.Log(
                $"[SPECIAL GIFT] Spawned " +
                $"{specialSpawnCount}/2 at {specialPosition}"
            );

            // Bước tiếp theo:
            // Gửi Network Event tới tất cả Client
            // để hiển thị thông báo Special Gift.
        }


        private bool SpawnGift(Vector3 spawnPosition, ScoringGiftType giftType)
        {
            NetworkObject prefab = GetGiftPrefab(giftType);

            if (prefab == null)
                return false;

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
                spawnRegistry.Register(giftObject);
            }
            activeGifts.Add(giftInstanceId, gift);
            if (giftType == ScoringGiftType.COMMON)
            {
                giftSpawnPhases[giftInstanceId] = currentSpawnPhase;
            }
            Debug.Log(
                $"[GIFT SPAWN] Spawned " +
                $"Id={giftInstanceId}, " +
                $"Type={giftType}, " +
                $"Prefab={prefab.name}, " +
                $"Current={activeGifts.Count}/" +
                $"{GetMaxGiftsForPlayerCount(activeMatchRoom.Players.Count)}, " +
                $"Weight={gift.Weight.Value}"
            );
            return true;
        }

        private void CleanupInvalidGifts()
        {
            List<int> invalidIds = new();

            foreach (var pair in activeGifts)
            {
                if (pair.Value == null || !pair.Value.IsSpawned)
                {
                    invalidIds.Add(pair.Key);
                }
            }

            foreach (int id in invalidIds)
            {
                activeGifts.Remove(id);
                giftSpawnPhases.Remove(id);
            }
        }

        private void StopSpawning(bool despawnRemainingGifts)
        {
            isRunning = false;

            if (spawnRoutine != null)
            {
                StopCoroutine(spawnRoutine);
                spawnRoutine = null;
            }

            if (despawnRemainingGifts &&
                activeGifts != null)
            {
                foreach (NetworkScoringGift gift
                         in activeGifts.Values)
                {
                    if (gift != null &&
                        gift.IsSpawned)
                    {
                        gift.NetworkObject.Despawn(true);
                    }
                }

                activeGifts.Clear();
            }

            nextGiftInstanceId = 1;
            nextGiftType = 0;

            currentSpawnPhase = 0;
            specialSpawnCount = 0;
            pendingSpecialSpawns = 0;
            giftSpawnPhases.Clear();
            Debug.Log("[GIFT SPAWN] Stopped.");
        }

        public bool TryGetActiveGift(
            int giftInstanceId,
            out NetworkScoringGift networkScoringGift)
        {
            networkScoringGift = null;

            if (giftInstanceId <= 0)
                return false;

            if (activeGifts == null)
                return false;

            if (!activeGifts.TryGetValue(
                    giftInstanceId,
                    out networkScoringGift))
            {
                return false;
            }

            if (networkScoringGift == null ||
                !networkScoringGift.IsSpawned)
            {
                return false;
            }

            return true;
        }

        public bool RemoveActiveGift(
            int giftInstanceId)
        {
            if (giftInstanceId <= 0)
                return false;

            if (activeGifts == null)
                return false;

            giftSpawnPhases.Remove(giftInstanceId);
            return activeGifts.Remove(giftInstanceId);
        }

        public bool TrySpawnDroppedGift(
            CarriedGift carriedGift,
            Vector3 position)
        {
            if (!isRunning ||
                activeGifts == null ||
                carriedGift == null)
            {
                return false;
            }

            NetworkObject prefab =
                GetGiftPrefab(carriedGift.GiftType);

            if (prefab == null)
                return false;

            NetworkObject giftObject = Instantiate(
                prefab,
                position,
                Quaternion.identity
            );

            NetworkScoringGift gift =
                giftObject.GetComponent<NetworkScoringGift>();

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

            activeGifts.Add(newId, gift);

            Debug.Log(
                $"[GIFT DROP] Id={newId}, " +
                $"Type={gift.GiftType.Value}, " +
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
            if (room == null || activeMatchRoom != room)
                return;

            StopSpawning(true);
            activeMatchRoom = null;
        }
        public List<NetworkScoringGift> GetActiveGifts()
        {
            List<NetworkScoringGift> gifts = new();

            if (activeGifts == null)
                return gifts;

            foreach (NetworkScoringGift gift in activeGifts.Values)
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

        private Transform[] GetCommonAnchorsForPhase()
        {
            return currentSpawnPhase switch
            {
                1 => villageGiftAnchors,
                2 => lakeGiftAnchors,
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

            if (elapsed < 240d)
                return 1;

            if (elapsed < 480d)
                return 2;

            return 3;
        }


        private void RefreshSpawnPhase()
        {
            int newPhase = ResolveSpawnPhase();

            if (newPhase == currentSpawnPhase)
                return;

            int oldPhase = currentSpawnPhase;

            if (oldPhase < 2 && newPhase >= 2)
                pendingSpecialSpawns++;

            if (oldPhase < 3 && newPhase >= 3)
                pendingSpecialSpawns++;

            currentSpawnPhase = newPhase;
            if (oldPhase != 2 && newPhase == 2)
            {
                SpawnMissingGifts();
            }
            double elapsed =
    NetworkManager.Singleton.ServerTime.Time
    - activeMatchRoom.MatchStartTime;

            Debug.Log(
                $"[GIFT PHASE] {oldPhase} -> {newPhase} | " +
                $"Elapsed={elapsed:F1}s | " +
                $"PendingSpecial={pendingSpecialSpawns} | " +
                $"ActiveGifts={activeGifts.Count}"
            );
        }


    }
}