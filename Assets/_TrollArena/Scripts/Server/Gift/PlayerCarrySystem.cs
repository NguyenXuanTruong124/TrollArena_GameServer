using System.Collections.Generic;
using System;
using TrollArena.Server.Room;
using TrollArena.Server.Session;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class PlayerCarrySystem : MonoBehaviour
    {
        private readonly Dictionary<ulong, PlayerCarryState> carryStates = new();
        [SerializeField] private RoomManager roomManager;
        [SerializeField] private PlayerSessionManager playerSessionManager;
        private const int MaxCarryGifts = 6;
        private void OnEnable()
        {
            if(roomManager != null)
            {
                roomManager.RoomStateChanged += HandleRoomStateChanged;
            }
            if (playerSessionManager != null)
            {
                playerSessionManager.PlayerSessionRemoved += HandlePlayerLeave;
            }
        }

        private void OnDisable()
        {
            if (roomManager != null)
            {
                roomManager.RoomStateChanged -= HandleRoomStateChanged;
            }
            if(playerSessionManager != null)
            {
                playerSessionManager.PlayerSessionRemoved -= HandlePlayerLeave;
            }
        }
        public bool TryGetCarryState(
            ulong clientId,
            out PlayerCarryState carryState)
        {
            bool found = carryStates.TryGetValue(
        clientId,
        out carryState
    );
            Debug.Log(
        $"[DEPOSIT CARRY] Client={clientId} | " +
        $"Found={found} | " +
        $"Count={(found && carryState != null ? carryState.Count : 0)}"
    );
            return found;
        }


        public bool TryAddGift(
            ulong clientId,
            CarriedGift carriedGift)
        {
            if (carriedGift == null)
                return false;

            PlayerCarryState carryState =
                GetOrCreateCarryState(clientId);

            if (carryState == null)
                return false;

            if (carryState.Count >= MaxCarryGifts)
            {
                return false;
            }

            if (!carryState.AddGift(carriedGift))
                return false;

            UpdatePlayerStamina(
                clientId,
                carryState.TotalWeight
            );

            Debug.Log(
                $"[CARRY] Gift added | " +
                $"Client={clientId} | " +
                $"Count={carryState.Count}/{MaxCarryGifts}"
            );

            return true;
        }


        public bool TryAddGiftForPickup(
            ulong clientId,
            CarriedGift gift,
            Func<bool> commitWorldPickup)
        {
            if (gift == null || commitWorldPickup == null) return false;

            bool existed = carryStates.TryGetValue(clientId, out PlayerCarryState state);
            if (!existed) state = new PlayerCarryState(clientId);
            if (state.Count >= MaxCarryGifts || !state.AddGift(gift)) return false;

            bool committed = false;
            try
            {
                if (!existed) carryStates.Add(clientId, state);
                if (!commitWorldPickup()) return false;
                committed = true;

                // Pickup publication/recovery refreshes stamina after the world commit.
                return true;
            }
            finally
            {
                if (!committed)
                {
                    state.RemoveGift(gift.GiftId);
                    if (!existed) carryStates.Remove(clientId);
                }
            }
        }

        public PlayerCarryState GetOrCreateCarryState(
            ulong clientId)
        { 
            if(carryStates.TryGetValue(clientId, out PlayerCarryState playerCarryState))
            {
                return playerCarryState;
            }
            playerCarryState = new PlayerCarryState(clientId); 
            carryStates.Add(clientId, playerCarryState);
            return playerCarryState;
        }

        private void HandlePlayerLeave(ulong clientId) 
        { 
            carryStates.Remove(clientId);
            Debug.Log(
                $"Client id = {clientId} disconnected " +
                $"Removed PlayerCarryState "
                );
        }

        public bool ClearCarryState(ulong clientId)
        {
            if(!carryStates.TryGetValue(clientId,out PlayerCarryState playerCarryState)) return false;
            playerCarryState.Clear();
            UpdatePlayerStamina(clientId, playerCarryState.TotalWeight);
            return true;
        }

        private void HandleRoomStateChanged(GameRoom room)
        {
            if (room == null || room.RoomState != RoomState.ENDED) return;

            foreach (RoomPlayer player in room.Players.Values)
            {
                if (player == null)
                    continue;

                ClearCarryState(player.ClientId);
                carryStates.Remove(player.ClientId);
            }

            Debug.Log($"[CARRY] Cleared Room={room.RoomId}");
        }

        public bool TryCreateSnapshot(
            ulong clientId,
            out PlayerCarrySnapshot playerCarrySnapshot)
        {
            if (!carryStates.TryGetValue(clientId, out PlayerCarryState playerCarryState))
            {
                playerCarrySnapshot = default;
                return false;
            }
            Debug.Log(
        $"[SERVER SNAPSHOT] Client={clientId} | " +
        $"CarryCount={playerCarryState.Count}"
    );
            List<CarriedGiftSnapshot> carriedGiftSnapshots = new();
            foreach(CarriedGift carriedGift in playerCarryState.Gifts)
            {
                if(carriedGift == null) continue;
                CarriedGiftSnapshot carriedGiftSnapshot = new CarriedGiftSnapshot(carriedGift.GiftId, carriedGift.GiftType, carriedGift.Weight);
                carriedGiftSnapshots.Add(carriedGiftSnapshot);
                
            }
            playerCarrySnapshot = new PlayerCarrySnapshot(clientId, carriedGiftSnapshots.ToArray());
            return true;
        }

        private void UpdatePlayerStamina(ulong clientId, int totalWeight)
        {
            if (!playerSessionManager.TryGetSession(clientId, out PlayerSession playerSession)) return;
            if (playerSession == null) return;
            GameObject playerObject = playerSession.PlayerObject?.gameObject;
            if (playerObject == null) return;
            NetworkPlayerStamina playerStamina = playerObject.GetComponent<NetworkPlayerStamina>();
            if (playerStamina == null) return;
            playerStamina.ServerUpdateCarryWeight(totalWeight);
        }

        public int DropAllGifts(ulong clientId, Vector3 deathPosition, ScoringGiftSpawnSystem giftSpawnSystem)
        {
            if (giftSpawnSystem == null) return 0;
            if (roomManager == null)
                return 0;

            if (!roomManager.TryGetRoomByClientId(clientId, out GameRoom room))
                return 0;

            if (room == null || room.RoomState != RoomState.IN_MATCH)
                return 0;
            if (!carryStates.TryGetValue(clientId, out var carryState)) return 0;
            List<CarriedGift> gifts = new(carryState.Gifts);
            int droppedCount = 0;
            for (int i = 0; i < gifts.Count; i++)
            {
                CarriedGift gift = gifts[i];
                float angle = i * Mathf.PI * 2f / Mathf.Max(1, gifts.Count);
                Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 1.5f;
                Vector3 dropPosition = ResolveSafeDropPosition(deathPosition + offset, deathPosition, room);
                if (!giftSpawnSystem.TrySpawnDroppedGift(room.RoomId, gift, dropPosition)) continue;

                if (carryState.RemoveGift(gift.GiftId)) droppedCount++;
            }

            UpdatePlayerStamina(clientId, carryState.TotalWeight);

            Debug.Log(
                $"[PLAYER DROP] Client={clientId}, " +
                $"Dropped={droppedCount}, Remaining={carryState.Count}"
            );

            return droppedCount;
        }
        public bool TryRemoveGift(ulong clientId, int giftId)
        {
            if (!carryStates.TryGetValue(clientId, out PlayerCarryState carryState)) return false;

            if (!carryState.RemoveGift(giftId)) return false;

            UpdatePlayerStamina(clientId, carryState.TotalWeight);
            return true;
        }

        public bool TryGetMatchRoom(ulong clientId, out GameRoom room)
        {
            room = null;
            return roomManager != null
                && roomManager.TryGetRoomByClientId(clientId, out room)
                && room != null && room.RoomState == RoomState.IN_MATCH
                && room.Players.ContainsKey(clientId);
        }

        // No stamina/network callbacks until carry and score have both committed.
        public bool TryRemoveGiftForDeposit(ulong clientId, CarriedGift gift, Func<bool> commitScore,
            GiftScoreSystem.DepositScoreCommit scoreCommit)
        {
            if (gift == null || commitScore == null || scoreCommit == null || scoreCommit.IsCommitted
                || !carryStates.TryGetValue(clientId, out PlayerCarryState state)
                || !state.TryGetGift(gift.GiftId, out CarriedGift current)
                || !ReferenceEquals(current, gift) || !state.RemoveGift(gift.GiftId)) return false;

            bool committed = false;
            try
            {
                bool reportedSuccess = commitScore();
                committed = scoreCommit.IsCommitted;
                if (reportedSuccess != committed)
                    Debug.LogError($"[DEPOSIT COMMIT] Callback/receipt mismatch | Client={clientId} | Gift={gift.GiftId} | Committed={committed}");
                return committed;
            }
            catch (Exception exception)
            {
                committed = scoreCommit.IsCommitted;
                Debug.LogError($"[DEPOSIT COMMIT] Callback exception | Client={clientId} | Gift={gift.GiftId} | Committed={committed} | {exception}");
                return committed;
            }
            finally
            {
                if (!committed) state.AddGift(gift);
            }
        }

        public void RefreshCarryWeight(ulong clientId)
        {
            if (carryStates.TryGetValue(clientId, out PlayerCarryState state))
                UpdatePlayerStamina(clientId, state.TotalWeight);
        }

        private static Vector3 ResolveSafeDropPosition(Vector3 desiredPosition, Vector3 origin, GameRoom room)
        {
            float minWalkableY = room != null && room.SelectedMapId == MapId.Arena ? 12.0f : -1.0f;

            // 1. Try raycasting down from desired position onto solid non-hazard walkable ground
            if (TryFindWalkableGround(desiredPosition, minWalkableY, out Vector3 safePos))
                return safePos;

            // 2. Try expanding radial ring around origin
            float[] radii = { 2.0f, 3.5f, 5.5f };
            for (int r = 0; r < radii.Length; r++)
            {
                for (int s = 0; s < 8; s++)
                {
                    float rad = s * Mathf.PI * 0.25f;
                    Vector3 candidate = origin + new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * radii[r];
                    if (TryFindWalkableGround(candidate, minWalkableY, out safePos))
                        return safePos;
                }
            }

            // 3. Fallback: nearest active map gift anchor so dropped gifts never land in lava/lake/void
            Gameplay.ServerMapController mapCtrl = UnityEngine.Object.FindFirstObjectByType<Gameplay.ServerMapController>();
            if (mapCtrl != null && mapCtrl.ActiveGiftSpawnPoints != null)
            {
                Transform best = null;
                float bestDistSq = float.MaxValue;
                Transform[] pool = mapCtrl.ActiveGiftSpawnPoints.VillageGiftAnchors;
                if (pool != null)
                {
                    for (int i = 0; i < pool.Length; i++)
                    {
                        if (pool[i] == null) continue;
                        float d = (pool[i].position - origin).sqrMagnitude;
                        if (d < bestDistSq)
                        {
                            bestDistSq = d;
                            best = pool[i];
                        }
                    }
                }
                if (best != null) return best.position + Vector3.up * 0.15f;
            }

            return desiredPosition;
        }

        private static bool TryFindWalkableGround(Vector3 probe, float minWalkableY, out Vector3 groundPos)
        {
            groundPos = default;
            Vector3 rayOrigin = new Vector3(probe.x, probe.y + 4.0f, probe.z);
            RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 14.0f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (hits == null || hits.Length == 0) return false;

            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col.CompareTag("Player")) continue;
                if (col.GetComponentInParent<NetworkScoringGift>() != null) continue;

                string n = col.name;
                if (n.IndexOf("Lava", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Liquid", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Hazard", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("OutOfBounds", StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;

                if (hits[i].point.y < minWalkableY) return false;
                if (Vector3.Angle(hits[i].normal, Vector3.up) > 45f) return false;

                groundPos = hits[i].point + Vector3.up * 0.15f;
                return true;
            }

            return false;
        }
    }
}
