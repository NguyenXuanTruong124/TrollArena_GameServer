using System;
using TrollArena.Shared.Gift;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class GiftNetworkHandler : MonoBehaviour
    {
        [SerializeField] private GiftPickupSystem giftPickupSystem;
        [SerializeField] private PlayerCarrySystem playerCarrySystem;
        [SerializeField] private GiftDepositSystem giftDepositSystem;
        private void OnEnable()
        {
            GiftNetworkBridge.PickupGiftRequested += HandlePickupGift;
            GiftNetworkBridge.DepositRequested += HandleDepositGift;
        }

        private void OnDisable()
        {
            GiftNetworkBridge.PickupGiftRequested -= HandlePickupGift;
            GiftNetworkBridge.DepositRequested -= HandleDepositGift;
        }

        private void HandlePickupGift(
            int giftInstanceId,
            ulong clientId,
            GiftNetworkBridge giftNetworkBridge)
        {
            if (giftInstanceId <= 0)
            {
                Debug.Log("Invalid instance id");
                return;
            }
            if (giftPickupSystem == null)
            {
                Debug.Log("gift is null");
                return;
            }
            if(!giftPickupSystem.TryPickUp(giftInstanceId, clientId, out PlayerCarrySnapshot playerCarrySnapshot))
            {
                return;
            }
            giftNetworkBridge.SyncCarrySnapshotRpc(playerCarrySnapshot, giftNetworkBridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        private void HandleDepositGift(
    ulong clientId,
    GiftNetworkBridge giftNetworkBridge)
        {
            Debug.Log($"[DEPOSIT] Request received | ClientId={clientId}");

            if (giftDepositSystem == null)
            {
                Debug.LogError("[DEPOSIT] FAILED | GiftDepositSystem is null");
                return;
            }

            if (playerCarrySystem == null)
            {
                Debug.LogError("[DEPOSIT] FAILED | PlayerCarrySystem is null");
                return;
            }

            if (giftNetworkBridge == null)
            {
                Debug.LogError("[DEPOSIT] FAILED | GiftNetworkBridge is null");
                return;
            }

            Debug.Log("[DEPOSIT] Dependencies OK");

            if (!giftDepositSystem.TryDeposit(
                clientId,
                out DepositResult depositResult))
            {
                Debug.LogWarning(
                    $"[DEPOSIT] FAILED | TryDeposit returned false | ClientId={clientId}"
                );
                return;
            }

            if (depositResult == null)
            {
                Debug.LogError(
                    $"[DEPOSIT] FAILED | DepositResult is null | ClientId={clientId}"
                );
                return;
            }

            Debug.Log(
                $"[DEPOSIT] Deposit successful | " +
                $"ClientId={depositResult.ClientId} | " +
                $"BaseId={depositResult.BaseId} | " +
                $"GiftCount={depositResult.Count}"
            );

            foreach (DepositedGift gift in depositResult.DepositedGifts)
            {
                Debug.Log(
                    $"[DEPOSIT GIFT] " +
                    $"GiftId={gift.GiftId} | " +
                    $"Type={gift.GiftType}"
                );
            }

            if (!playerCarrySystem.TryCreateSnapshot(
                clientId,
                out PlayerCarrySnapshot playerCarrySnapshot))
            {
                Debug.LogError(
                    $"[DEPOSIT] FAILED | Could not create carry snapshot | ClientId={clientId}"
                );
                return;
            }

            Debug.Log(
                $"[DEPOSIT] Carry snapshot created | " +
                $"ClientId={playerCarrySnapshot.ClientId} | " +
                $"RemainingGiftCount={playerCarrySnapshot.Count}"
            );

            giftNetworkBridge.SyncCarrySnapshotRpc(
                playerCarrySnapshot,
                giftNetworkBridge.RpcTarget.Single(
                    clientId,
                    RpcTargetUse.Temp
                )
            );

            Debug.Log(
                $"[DEPOSIT] Snapshot sent to client | " +
                $"ClientId={clientId} | " +
                $"RemainingGiftCount={playerCarrySnapshot.Count}"
            );
        }
    }
}
