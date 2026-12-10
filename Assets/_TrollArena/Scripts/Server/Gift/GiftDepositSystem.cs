using System;
using System.Collections.Generic;
using TrollArena.Shared.Gift;
using TrollArena.Server.Room;
using TrollArena.Shared.Player;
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
        private readonly HashSet<ulong> committingDeposits = new();
        private class DepositProgress
        {
            public int GiftId;
            public double EndTime;
            public NetworkObject Player;
            public SantaBase Base;
            public GameRoom Room;
            public string MatchSessionId;
            public CarriedGift Gift;
            public DepositResult Result;
            public NetworkPlayerState State;
            public bool Interrupted;
            public void EligibilityChanged(bool previous, bool current)
            {
                if (!State.IsAlive.Value || State.IsActionDisabled) Interrupted = true;
            }
            public void MovementChanged(ForcedMovementPhase previous, ForcedMovementPhase current)
            {
                if (current != ForcedMovementPhase.Normal) Interrupted = true;
            }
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
            if (!NetworkManager.Singleton.ConnectedClients.ContainsKey(clientId)) return false;

            if (sessionManager == null || santaBaseSystem == null || playerCarrySystem == null) return false;

            if (!sessionManager.TryGetSession(clientId, out var session)) return false;

            if (session?.PlayerObject == null || !session.PlayerObject.IsSpawned) return false;
            if (session.PlayerObject.OwnerClientId != clientId) return false;
            NetworkPlayerState state = session.PlayerObject.GetComponent<NetworkPlayerState>();
            if (state == null || !state.IsAlive.Value || state.IsActionDisabled
                || state.IsInForcedMovement) return false;
            if (!playerCarrySystem.TryGetMatchRoom(clientId, out _)) return false;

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
            // Admission only: committed transaction completion and internal cleanup are unchanged.
            if (sessionManager == null || !sessionManager.TryGetSession(clientId, out var admissionSession) ||
                admissionSession?.PlayerObject == null ||
                !(admissionSession.PlayerObject.GetComponent<NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(clientId) ?? false)) return false;
            if (activeDeposits.ContainsKey(clientId) || committingDeposits.Contains(clientId))
                return false;

            if (!TryGetValidDepositContext(
                    clientId, out SantaBase santaBase,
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
            if (!sessionManager.TryGetSession(clientId, out var session)
                || !playerCarrySystem.TryGetMatchRoom(clientId, out GameRoom room)) return false;

            double serverTime =
                NetworkManager.Singleton.ServerTime.Time;

            activeDeposits[clientId] = new DepositProgress
            {
                GiftId = selectedGift.GiftId,
                EndTime = serverTime + depositDuration,
                Player = session.PlayerObject,
                Base = santaBase,
                Room = room,
                MatchSessionId = room.MatchSessionId,
                Gift = selectedGift
            };
            DepositProgress progress = activeDeposits[clientId];
            progress.State = session.PlayerObject.GetComponent<NetworkPlayerState>();
            progress.State.IsAlive.OnValueChanged += progress.EligibilityChanged;
            progress.State.IsStunned.OnValueChanged += progress.EligibilityChanged;
            progress.State.IsThunderShocked.OnValueChanged += progress.EligibilityChanged;
            progress.State.MovementPhase.OnValueChanged += progress.MovementChanged;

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

            if (!TryGetProgressContext(clientId, progress, out SantaBase santaBase, out PlayerCarryState carryState))
            {
                CancelDeposit(clientId);
                return false;
            }

            if (!carryState.TryGetGift(progress.GiftId, out CarriedGift gift))
            {
                CancelDeposit(clientId);
                return false;
            }

            progress.Result ??= new DepositResult(
                clientId,
                santaBase.BaseId,
                new[]
                {
                    new DepositedGift(
                        gift.GiftId, gift.GiftType)
                });
            depositResult = progress.Result;

            return true;
        }

        public bool CommitDeposit(
            ulong clientId,
            int giftId)
        {
            if (!IsServerReady()) return false;
            if (committingDeposits.Contains(clientId)) return false;

            if (!activeDeposits.TryGetValue(clientId, out DepositProgress progress)) return false;

            if (progress.GiftId != giftId) return false;

            if (NetworkManager.Singleton.ServerTime.Time < progress.EndTime) return false;

            if (!TryGetProgressContext(clientId, progress, out _, out _)) return false;

            if (!playerCarrySystem.TryRemoveGift(clientId, giftId)) return false;

            CancelDeposit(clientId);
            return true;
        }
        public bool CommitDeposit(ulong clientId)
        {
            // Retain the API, but never clear an unvalidated or unfinished carry.
            return TryCompleteDeposit(clientId, out DepositResult result)
                && CommitDeposit(clientId, result.DepositedGifts[0].GiftId);
        }

        public bool TryCommitDeposit(ulong clientId, DepositResult result, Func<bool> commitScore,
            GiftScoreSystem.DepositScoreCommit scoreCommit)
        {
            if (result == null || result.ClientId != clientId || result.Count != 1
                || result.DepositedGifts[0] == null || commitScore == null
                || scoreCommit == null || scoreCommit.IsCommitted
                || !IsServerReady() || !committingDeposits.Add(clientId)) return false;
            try
            {
                if (!activeDeposits.TryGetValue(clientId, out DepositProgress progress)
                    || !ReferenceEquals(result, progress.Result)
                    || NetworkManager.Singleton.ServerTime.Time < progress.EndTime
                    || !TryGetProgressContext(clientId, progress, out SantaBase santaBase, out _)
                    || result.BaseId != santaBase.BaseId
                    || result.DepositedGifts[0].GiftId != progress.GiftId
                    || result.DepositedGifts[0].GiftType != progress.Gift.GiftType) return false;

                // Consume this attempt before invoking score code; re-entry cannot reuse it.
                CancelDeposit(clientId);
                return playerCarrySystem.TryRemoveGiftForDeposit(clientId, progress.Gift, commitScore, scoreCommit);
            }
            finally
            {
                committingDeposits.Remove(clientId);
            }
        }

        private bool TryGetProgressContext(ulong clientId, DepositProgress progress,
            out SantaBase santaBase, out PlayerCarryState carryState)
        {
            if (!TryGetValidDepositContext(clientId, out santaBase, out carryState)) return false;
            if (progress.Interrupted) return false;
            return santaBase == progress.Base
                && sessionManager.TryGetSession(clientId, out var session)
                && session.PlayerObject == progress.Player
                && playerCarrySystem.TryGetMatchRoom(clientId, out GameRoom room)
                && ReferenceEquals(room, progress.Room) && room.MatchSessionId == progress.MatchSessionId
                && carryState.TryGetGift(progress.GiftId, out CarriedGift gift)
                && ReferenceEquals(gift, progress.Gift);
        }

        public bool CancelDeposit(ulong clientId)
        {
            if (!activeDeposits.TryGetValue(clientId, out DepositProgress progress)) return false;
            activeDeposits.Remove(clientId);
            if (progress.State != null)
            {
                progress.State.IsAlive.OnValueChanged -= progress.EligibilityChanged;
                progress.State.IsStunned.OnValueChanged -= progress.EligibilityChanged;
                progress.State.IsThunderShocked.OnValueChanged -= progress.EligibilityChanged;
                progress.State.MovementPhase.OnValueChanged -= progress.MovementChanged;
            }
            return true;
        }


        public bool IsDepositing(ulong clientId)
        {
            return activeDeposits.ContainsKey(clientId);
        }


        public bool CanContinueDeposit(ulong clientId)
        {
            if (!activeDeposits.TryGetValue(clientId, out DepositProgress progress))
                return false;

            return TryGetProgressContext(clientId, progress, out _, out _);
        }

        private void OnDisable()
        {
            foreach (ulong clientId in new List<ulong>(activeDeposits.Keys)) CancelDeposit(clientId);
        }
    }
}
