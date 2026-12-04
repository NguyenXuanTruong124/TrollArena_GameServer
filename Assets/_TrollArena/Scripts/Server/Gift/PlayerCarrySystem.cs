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

        public void RemovePermanentlyLeftPlayer(ulong clientId)
        {
            // Existing disconnect policy discards carry; leaving does not create death drops.
            ClearCarryState(clientId);
            carryStates.Remove(clientId);
        }

        public bool TryTransferCarryState(ulong oldClientId, ulong newClientId)
        {
            if (oldClientId == newClientId) return true;
            if (!carryStates.TryGetValue(oldClientId, out PlayerCarryState state))
                return true;
            if (carryStates.ContainsKey(newClientId)) return false;
            carryStates.Add(newClientId, state);
            carryStates.Remove(oldClientId);
            state.UpdateClientId(newClientId);
            return true;
        }
        public bool CanTransferCarryState(ulong from, ulong to) => from == to || !carryStates.ContainsKey(to);
        public bool TryGetReconnectCarryState(ulong clientId, out PlayerCarryState state) => carryStates.TryGetValue(clientId, out state);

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
            GameObject playerObject = null;
            if (playerSessionManager.TryGetSession(clientId, out PlayerSession playerSession))
                playerObject = playerSession.PlayerObject?.gameObject;
            if (playerObject == null && roomManager.TryResolveParticipant(clientId, out _, out RoomPlayer participant))
                playerObject = participant.PlayerObject?.gameObject;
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
                Vector3 dropPosition = deathPosition + offset;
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

        
        public bool TryRemoveGiftForDeposit(ulong clientId, CarriedGift gift, Func<bool> commitScore,
            GiftScoreSystem.DepositScoreCommit scoreCommit)
        {
            if (gift == null || commitScore == null || scoreCommit == null || scoreCommit.IsCommitted
                || !carryStates.TryGetValue(clientId, out PlayerCarryState state)
                || !state.TryGetGift(gift.GiftId, out CarriedGift current)
                || !ReferenceEquals(current, gift)) return false;
            int originalIndex = state.GetGiftIndex(gift.GiftId);

            if (originalIndex < 0) return false;

            if (!state.RemoveGift(gift.GiftId)) return false;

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
                //if (!committed) state.AddGift(gift);
                if (!committed)
                {
                    if (!state.InsertGift(gift, originalIndex))
                    {
                        Debug.LogError(
                            $"[DEPOSIT ROLLBACK] Restore failed | " +
                            $"Client={clientId} | Gift={gift.GiftId}");
                    }
                }
            }
        }

        public void RefreshCarryWeight(ulong clientId)
        {
            if (carryStates.TryGetValue(clientId, out PlayerCarryState state))
                UpdatePlayerStamina(clientId, state.TotalWeight);
        }
    }
}
