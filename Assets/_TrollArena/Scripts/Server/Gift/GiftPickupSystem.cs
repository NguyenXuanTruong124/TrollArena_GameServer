using System;
using TrollArena.Server.Session;
using TrollArena.Shared.Gift;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class GiftPickupSystem : MonoBehaviour
    {
        [SerializeField] private PlayerSessionManager playerSessionManager;
        [SerializeField] private ScoringGiftSpawnSystem giftSpawnSystem;
        [SerializeField] private float pickupDistance = 1f;
        [SerializeField] private PlayerCarrySystem playerCarrySystem;

        public bool TryPickUp(
            int giftInstanceId,
            ulong clientId,
            out PlayerCarrySnapshot playerCarrySnapshot)
        {
            playerCarrySnapshot = new();
            if (playerSessionManager == null)
            {
                return false;
            }
            if (giftSpawnSystem == null)
            {
                return false;
            }
            if (playerCarrySystem == null)
            {
                return false;
            }
            if (!playerSessionManager.TryGetSession(clientId, out PlayerSession session))
            {
                return false;
            }
            if (session.PlayerObject == null)
            {
                return false;
            }
            if (!session.PlayerObject.IsSpawned)
            {
                return false;
            }
            if (!giftSpawnSystem.TryGetActiveGift(giftInstanceId, out NetworkScoringGift networkScoringGift))
            {
                return false;
            }
            if (networkScoringGift == null) return false;
            float distance = Vector3.Distance(session.PlayerObject.transform.position, networkScoringGift.transform.position);
            if (distance > pickupDistance) return false;
            int giftId = networkScoringGift.GiftInstanceId.Value;
            ScoringGiftType giftType = networkScoringGift.GiftType.Value;
            int weight = networkScoringGift.Weight.Value;
            CarriedGift carriedGift = new CarriedGift(giftId, giftType, weight);
            
            if (!playerCarrySystem.TryAddGift(clientId, carriedGift))
            {
                return false;
            }
            if (playerCarrySystem.TryGetCarryState(clientId, out PlayerCarryState carryState))
            {
                Debug.Log(
                    $"[CARRY] Client={clientId} | " +
                    $"GiftId={giftId} | " +
                    $"Type={giftType} | " +
                    $"Count={carryState.Count}"
                );
            }
            if (!giftSpawnSystem.RemoveActiveGift(giftInstanceId))
            {
                return false;
            }
            if (networkScoringGift.IsSpawned)
            {
                networkScoringGift.NetworkObject.Despawn();
            }
            if (!playerCarrySystem.TryCreateSnapshot(clientId, out playerCarrySnapshot)) return false;
            return true;
        }
    }
}
