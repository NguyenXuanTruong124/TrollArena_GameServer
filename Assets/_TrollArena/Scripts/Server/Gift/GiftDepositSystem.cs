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

        public bool TryDeposit(
    ulong clientId,
    out DepositResult depositResult)
        {
            depositResult = null;

            if (sessionManager == null)
            {
                return false;
            }

            if (santaBaseSystem == null)
            {
                return false;
            }

            if (playerCarrySystem == null)
            {
                return false;
            }

            if (!sessionManager.TryGetSession(clientId, out var session))
            {
                return false;
            }

            if (session == null)
            {
                return false;
            }

            NetworkObject player = session.PlayerObject;

            if (player == null)
            {
                return false;
            }

            if (!player.IsSpawned)
            {
                return false;
            }

            if (!santaBaseSystem.TryFindBase(
                player.transform.position,
                out SantaBase santaBase))
            {
                return false;
            }

            if (santaBase == null)
            {
                return false;
            }

            if (!playerCarrySystem.TryGetCarryState(
                clientId,
                out var carryState))
            {
                return false;
            }

            if (carryState == null)
            {
                return false;
            }

            if (carryState.Count == 0)
            {
                return false;
            }

            List<DepositedGift> depositedGifts = new();

            foreach (CarriedGift gift in carryState.Gifts)
            {
                if (gift == null)
                {
                    continue;
                }

                DepositedGift depositedGift =
                    new(gift.GiftId, gift.GiftType);

                depositedGifts.Add(depositedGift);
            }

            if (depositedGifts.Count == 0)
            {
                return false;
            }

            depositResult = new DepositResult(
                clientId,
                santaBase.BaseId,
                depositedGifts.ToArray()
            );

            //if (!playerCarrySystem.ClearCarryState(clientId))
            //{
            //    depositResult = null;
            //    return false;
            //}
            return true;
        }

        public bool CommitDeposit(ulong clientId)
        {
            if (playerCarrySystem == null)
                return false;

            if (!playerCarrySystem.TryGetCarryState(
                clientId,
                out var carryState))
            {
                return false;
            }

            if (carryState == null || carryState.Count == 0)
                return false;

            return playerCarrySystem.ClearCarryState(clientId);
        }
    }
}
