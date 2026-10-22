using System;
using System.Collections.Generic;
using TrollArena.Shared.Gift;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class GiftDepositSystem : MonoBehaviour
    {
        [SerializeField] private PlayerSessionManager sessionManager;
        [SerializeField] private SantaBaseSystem santaBaseSystem;
        [SerializeField] private PlayerCarrySystem playerCarrySystem;

        [Header("Deposit Settings")]
        [SerializeField, Min(0.1f)] private float depositDuration = 2f;
        public float DepositDuration => depositDuration;
        private readonly Dictionary<ulong, DepositProgress> activeDeposits = new();
        private class DepositProgress
        {
            public int GiftId;
            public double EndTime;
        }
        private bool IsServerReady()
        {
            return NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
        }
        private bool TryGetValidDepositContext(
            ulong clientId,
            out SantaBase santaBase,
            out PlayerCarryState carryState)
        {
            santaBase = null;
            carryState = null;

            if (!IsServerReady()) return false;

            if (sessionManager == null || santaBaseSystem == null || playerCarrySystem == null) return false;

            if (!sessionManager.TryGetSession(clientId, out var session)) return false;

            if (session?.PlayerObject == null || !session.PlayerObject.IsSpawned) return false;

            if (!santaBaseSystem.TryFindBase(session.PlayerObject.transform.position, out santaBase)) return false;

            if (santaBase == null) return false;

            if (!playerCarrySystem.TryGetCarryState(clientId, out carryState)) return false;

            return carryState != null && carryState.Count > 0;
        }
        public bool TryDeposit(
            ulong clientId,
            out DepositResult depositResult)
        {
            depositResult = null;
            if (!TryGetValidDepositContext(clientId, out SantaBase santaBase, out PlayerCarryState carryState)) return false;
            List<DepositedGift> gifts = new();
            foreach (CarriedGift gift in carryState.Gifts)
            {
                if (gift == null) continue;

                gifts.Add(new DepositedGift(gift.GiftId, gift.GiftType));
            }

            if (gifts.Count == 0) return false;

            depositResult = new DepositResult(clientId, santaBase.BaseId, gifts.ToArray());

            return true;
        }

        public bool TryStartDeposit(ulong clientId)
        {
            if (activeDeposits.ContainsKey(clientId))
                return false;

            if (!TryGetValidDepositContext(
                    clientId, out _,
                    out PlayerCarryState carryState))
                return false;

            CarriedGift selectedGift = null;

            foreach (CarriedGift gift in carryState.Gifts)
            {
                if (gift == null) continue;
                selectedGift = gift;
                break;
            }

            if (selectedGift == null) return false;

            double serverTime =
                NetworkManager.Singleton.ServerTime.Time;

            activeDeposits[clientId] = new DepositProgress
            {
                GiftId = selectedGift.GiftId,
                EndTime = serverTime + depositDuration
            };

            Debug.Log(
                $"[DEPOSIT] Started | Client={clientId} | " +
                $"Gift={selectedGift.GiftId}");

            return true;
        }

        public bool TryCompleteDeposit(
            ulong clientId,
            out DepositResult depositResult)
        {
            depositResult = null;

            if (!IsServerReady()) return false;

            if (!activeDeposits.TryGetValue(clientId, out DepositProgress progress)) return false;

            double serverTime = NetworkManager.Singleton.ServerTime.Time;

            if (serverTime < progress.EndTime) return false;

            if (!TryGetValidDepositContext(clientId, out SantaBase santaBase, out PlayerCarryState carryState))
            {
                CancelDeposit(clientId);
                return false;
            }

            if (!carryState.TryGetGift(progress.GiftId, out CarriedGift gift))
            {
                CancelDeposit(clientId);
                return false;
            }

            depositResult = new DepositResult(
                clientId,
                santaBase.BaseId,
                new[]
                {
                    new DepositedGift(
                        gift.GiftId, gift.GiftType)
                });

            return true;
        }

        public bool CommitDeposit(
            ulong clientId,
            int giftId)
        {
            if (!IsServerReady()) return false;

            if (!activeDeposits.TryGetValue(clientId, out DepositProgress progress)) return false;

            if (progress.GiftId != giftId) return false;

            if (NetworkManager.Singleton.ServerTime.Time < progress.EndTime) return false;

            if (!TryGetValidDepositContext(clientId, out _, out PlayerCarryState carryState)) return false;

            if (!playerCarrySystem.TryRemoveGift(clientId, giftId)) return false;

            activeDeposits.Remove(clientId); 
            return true;
        }
        public bool CommitDeposit(ulong clientId)
        {
            if (playerCarrySystem == null) return false;

            return playerCarrySystem.ClearCarryState(clientId);
        }

        public bool CancelDeposit(ulong clientId)
        {
            return activeDeposits.Remove(clientId);
        }


        public bool IsDepositing(ulong clientId)
        {
            return activeDeposits.ContainsKey(clientId);
        }


        public bool CanContinueDeposit(ulong clientId)
        {
            if (!IsDepositing(clientId))
                return false;

            return TryGetValidDepositContext(
                clientId,
                out _,
                out _);
        }

        private void OnDisable()
        {
            activeDeposits.Clear();
        }
    }
}
