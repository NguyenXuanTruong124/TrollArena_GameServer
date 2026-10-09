using System.Collections;
using System.Collections.Generic;
using TrollArena.Server.Room;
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
        [SerializeField] private Transform[] spawnPoints;

        [Header("Spawn Settings")]
        [SerializeField] private int maxGiftsOnMap = 4;
        [SerializeField] private float respawnCheckInterval = 5f;
        [SerializeField] private ScoringGiftData[] ScoringGiftDatas;

        private Dictionary<int, NetworkScoringGift> activeGifts;

        private int nextGiftInstanceId = 1;

        private readonly List<ScoringGiftType> typeList = new();

        private int nextGiftType;

        private Coroutine spawnRoutine;
        private bool isRunning;

        private void OnEnable()
        {
            activeGifts = new Dictionary<int, NetworkScoringGift>();
            typeList.Clear();

            typeList.Add(ScoringGiftType.EDUCATION_BOOK);
            typeList.Add(ScoringGiftType.FOOD);
            typeList.Add(ScoringGiftType.WINTER_CLOTHES_BOX);
            typeList.Add(ScoringGiftType.NOTEBOOK_PACKAGE);
            typeList.Add(ScoringGiftType.MEDICAL_SUPPLIES);
            typeList.Add(ScoringGiftType.TOY);

            if (roomManager != null)
            {
                roomManager.RoomStateChanged += HandleRoomStateChanged;
            }
        }

        private void OnDisable()
        {
            if (roomManager != null)
            {
                roomManager.RoomStateChanged -= HandleRoomStateChanged;
            }

            StopSpawning(false);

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
                    StartSpawning();
                    break;

                case RoomState.ENDED:
                    StopSpawning(true);
                    break;
            }
        }

        private void StartSpawning()
        {
            if (isRunning)
                return;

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

            if (spawnPoints == null ||
                spawnPoints.Length == 0)
            {
                Debug.LogWarning(
                    "[GIFT SPAWN] No spawn points configured."
                );

                return;
            }

            isRunning = true;

            SpawnMissingGifts();

            spawnRoutine = StartCoroutine(SpawnRoutine());

            Debug.Log("[GIFT SPAWN] Started.");
        }

        private IEnumerator SpawnRoutine()
        {
            while (isRunning)
            {
                yield return new WaitForSeconds(
                    respawnCheckInterval
                );

                CleanupInvalidGifts();

                SpawnMissingGifts();
            }
        }

        private void SpawnMissingGifts()
        {
            if (!isRunning)
                return;

            CleanupInvalidGifts();

            int missingCount =
                maxGiftsOnMap - activeGifts.Count;

            if (missingCount <= 0)
                return;

            List<Transform> availablePoints =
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

                Transform point =
                    availablePoints[pointIndex];

                availablePoints.RemoveAt(
                    pointIndex
                );

                SpawnGift(point);
            }
        }

        private void SpawnGift(Transform spawnPoint)
        {
            if (spawnPoint == null)
                return;

            ScoringGiftType selected = GiftTypeSelection();

            NetworkObject prefab = GetGiftPrefab(selected);

            if (prefab == null)
                return;

            NetworkObject giftObject = Instantiate(
                prefab,
                spawnPoint.position,
                spawnPoint.rotation
            );

            NetworkScoringGift gift =
                giftObject.GetComponent<NetworkScoringGift>();

            if (gift == null)
            {
                Debug.LogError(
                    $"[GIFT SPAWN] NetworkScoringGift missing on {prefab.name}"
                );

                Destroy(giftObject.gameObject);
                return;
            }

            int giftInstanceId = nextGiftInstanceId++;

            gift.GiftInstanceId.Value = giftInstanceId;
            gift.GiftType.Value = selected;

            foreach (ScoringGiftData data in ScoringGiftDatas)
            {
                if (data.GiftType == selected)
                {
                    gift.Weight.Value = data.Weight;
                    break;
                }
            }

            giftObject.Spawn();

            activeGifts.Add(giftInstanceId, gift);

            Debug.Log(
                $"[GIFT SPAWN] Spawned " +
                $"Id={giftInstanceId}, " +
                $"Type={selected}, " +
                $"Prefab={prefab.name}, " +
                $"Current={activeGifts.Count}/{maxGiftsOnMap}, " +
                $"Weight={gift.Weight.Value}"
            );
        }

        private List<Transform> GetAvailableSpawnPoints()
        {
            List<Transform> availablePoints = new();

            foreach (Transform point in spawnPoints)
            {
                if (point == null)
                    continue;

                bool occupied = false;

                foreach (NetworkScoringGift gift
                         in activeGifts.Values)
                {
                    if (gift == null ||
                        !gift.IsSpawned)
                    {
                        continue;
                    }

                    if (Vector3.Distance(
                            point.position,
                            gift.transform.position)
                        < 0.5f)
                    {
                        occupied = true;
                        break;
                    }
                }

                if (!occupied)
                {
                    availablePoints.Add(point);
                }
            }

            return availablePoints;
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

            Debug.Log("[GIFT SPAWN] Stopped.");
        }

        private ScoringGiftType GiftTypeSelection()
        {
            if (typeList.Count == 0)
            {
                return ScoringGiftType.NONE;
            }

            ScoringGiftType selected = typeList[nextGiftType];

            nextGiftType++;

            if (nextGiftType >= typeList.Count)
            {
                nextGiftType = 0;
            }

            return selected;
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

            return activeGifts.Remove(
                giftInstanceId
            );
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
    }
}