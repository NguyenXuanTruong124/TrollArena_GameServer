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

            if (positionSampler == null || adaptiveSelector == null)
            {
                Debug.LogError(
                    "[GIFT SPAWN] Adaptive spawn dependencies missing."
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
                yield return new WaitForSeconds(respawnCheckInterval);

                CleanupInvalidGifts();

                SpawnMissingGifts(1);
            }
        }
        private void SpawnMissingGifts(int maxSpawnPerCall = int.MaxValue)
        {
            if (!isRunning || activeMatchRoom == null)
                return;

            CleanupInvalidGifts();

            int playerCount = activeMatchRoom.Players.Count;
            int maxGifts = GetMaxGiftsForPlayerCount(playerCount);

            int missingCount = maxGifts - activeGifts.Count;

            int spawnCount = Mathf.Min(missingCount, maxSpawnPerCall);

            if (spawnCount <= 0)
                return;

            if (sessionManager == null ||
                scoreSystem == null ||
                carrySystem == null ||
                catalog == null ||
                positionSampler == null ||
                adaptiveSelector == null)
                return;

            List<Vector3> playerPositions = new();
            List<AdaptiveGiftSelector.PlayerData> players = new();

            foreach (RoomPlayer player in activeMatchRoom.Players.Values)
            {
                if (player == null)
                    continue;

                if (!sessionManager.TryGetSession(
                    player.ClientId, out var session) ||
                    session?.PlayerObject == null)
                    continue;

                Vector3 position = session.PlayerObject.transform.position;

                scoreSystem.TryGetPlayerScore(
                    player.ClientId, out int score);

                playerPositions.Add(position);

                players.Add(new AdaptiveGiftSelector.PlayerData
                {
                    ClientId = player.ClientId,
                    Position = position,
                    Score = score
                });
            }

            if (players.Count == 0)
                return;

            List<AdaptiveGiftSelector.GiftData> giftTypes = new();

            foreach (ScoringGiftType type in typeList)
            {
                if (!catalog.TryGetGiftData(
                    type, out ScoringGiftData data) ||
                    data == null)
                    continue;

                giftTypes.Add(new AdaptiveGiftSelector.GiftData
                {
                    Type = type,
                    BaseScore = data.BaseScore,
                    BaseWeight = type == ScoringGiftType.SPECIAL
        ? specialSpawnWeight
        : commonSpawnWeight
                });
            }

            if (giftTypes.Count == 0)
                return;

            for (int i = 0; i < spawnCount; i++)
            {
                List<Vector3> existingPositions = new();

                foreach (NetworkScoringGift gift in activeGifts.Values)
                {
                    if (gift != null && gift.IsSpawned)
                        existingPositions.Add(gift.transform.position);
                }

                List<Vector3> positions = positionSampler.GenerateCandidates(playerPositions, existingPositions);
                if (spawnRegistry != null)
                {
                    positions = spawnRegistry.FilterAvailablePositions(positions);
                }
                if (positions.Count == 0)
                {
                    Debug.LogWarning(
                        "[GIFT SPAWN] No valid dynamic positions."
                    );
                    break;
                }

                AdaptiveGiftSelector.Candidate selected =
                    adaptiveSelector.Select(
                        positions,
                        players,
                        giftTypes,
                        positionSampler,
                        (clientId, type) =>
                            scoreSystem.GetComboCompletionRisk(
                                clientId, type, carrySystem)
                    );

                if (selected == null)
                {
                    Debug.LogWarning(
                        "[GIFT SPAWN] No reachable gift candidate."
                    );
                    break;
                }

                if (!SpawnGift(selected.Position, selected.Type))
                    break;
            }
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
    }
}