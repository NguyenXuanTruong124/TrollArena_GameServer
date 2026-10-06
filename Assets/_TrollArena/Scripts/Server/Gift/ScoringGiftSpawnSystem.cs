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
        [SerializeField] private NetworkObject giftPrefab;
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

            if (giftPrefab == null)
            {
                Debug.LogError(
                    "[GIFT SPAWN] Gift prefab not assigned."
                );

                return;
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

            spawnRoutine =
                StartCoroutine(SpawnRoutine());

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

            NetworkObject giftObject =
                Instantiate(
                    giftPrefab,
                    spawnPoint.position,
                    spawnPoint.rotation
                );

            NetworkScoringGift networkScoringGift =
                giftObject.GetComponent<NetworkScoringGift>();

            if (networkScoringGift == null)
            {
                Debug.LogError(
                    "[GIFT SPAWN] NetworkScoringGift missing."
                );

                Destroy(giftObject.gameObject);

                return;
            }

            int giftInstanceId = nextGiftInstanceId++;

            networkScoringGift.GiftInstanceId.Value =
                giftInstanceId;
            ScoringGiftType selected = GiftTypeSelection();
            networkScoringGift.GiftType.Value = selected;
            foreach (ScoringGiftData scoringGiftData in ScoringGiftDatas)
            {
                if(scoringGiftData.GiftType == selected)
                {
                    networkScoringGift.Weight.Value = scoringGiftData.Weight;
                    break;
                }
            }
            giftObject.Spawn();

            activeGifts.Add(
                giftInstanceId,
                networkScoringGift
            );

            Debug.Log(
                $"[GIFT SPAWN] Spawned " +
                $"Id={giftInstanceId}, " +
                $"Type={networkScoringGift.GiftType.Value}, " +
                $"Current={activeGifts.Count}/{maxGiftsOnMap} " + 
                $"Weight={networkScoringGift.Weight.Value}"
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
                if (pair.Value == null ||
                    !pair.Value.IsSpawned)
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
    }
}