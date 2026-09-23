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

            Debug.Log($"[DEPOSIT SYSTEM] Start | ClientId={clientId}");

            if (sessionManager == null)
            {
                Debug.LogError("[DEPOSIT SYSTEM] FAILED | SessionManager is null");
                return false;
            }

            if (santaBaseSystem == null)
            {
                Debug.LogError("[DEPOSIT SYSTEM] FAILED | SantaBaseSystem is null");
                return false;
            }

            if (playerCarrySystem == null)
            {
                Debug.LogError("[DEPOSIT SYSTEM] FAILED | PlayerCarrySystem is null");
                return false;
            }

            if (!sessionManager.TryGetSession(clientId, out var session))
            {
                Debug.LogWarning(
                    $"[DEPOSIT SYSTEM] FAILED | Session not found | ClientId={clientId}"
                );
                return false;
            }

            if (session == null)
            {
                Debug.LogError(
                    $"[DEPOSIT SYSTEM] FAILED | Session is null | ClientId={clientId}"
                );
                return false;
            }

            NetworkObject player = session.PlayerObject;

            if (player == null)
            {
                Debug.LogWarning(
                    $"[DEPOSIT SYSTEM] FAILED | PlayerObject is null | ClientId={clientId}"
                );
                return false;
            }

            if (!player.IsSpawned)
            {
                Debug.LogWarning(
                    $"[DEPOSIT SYSTEM] FAILED | PlayerObject is not spawned | ClientId={clientId}"
                );
                return false;
            }

            Debug.Log(
                $"[DEPOSIT SYSTEM] Player validated | " +
                $"ClientId={clientId} | " +
                $"Position={player.transform.position}"
            );

            if (!santaBaseSystem.TryFindBase(
                player.transform.position,
                out SantaBase santaBase))
            {
                Debug.LogWarning(
                    $"[DEPOSIT SYSTEM] FAILED | Player is not inside any Santa Base | " +
                    $"ClientId={clientId} | " +
                    $"Position={player.transform.position}"
                );
                return false;
            }

            if (santaBase == null)
            {
                Debug.LogError(
                    $"[DEPOSIT SYSTEM] FAILED | SantaBase returned null | ClientId={clientId}"
                );
                return false;
            }

            Debug.Log(
                $"[DEPOSIT SYSTEM] Santa Base found | " +
                $"ClientId={clientId} | " +
                $"BaseId={santaBase.BaseId}"
            );

            if (!playerCarrySystem.TryGetCarryState(
                clientId,
                out var carryState))
            {
                Debug.LogWarning(
                    $"[DEPOSIT SYSTEM] FAILED | CarryState not found | ClientId={clientId}"
                );
                return false;
            }

            if (carryState == null)
            {
                Debug.LogError(
                    $"[DEPOSIT SYSTEM] FAILED | CarryState is null | ClientId={clientId}"
                );
                return false;
            }

            if (carryState.Count == 0)
            {
                Debug.LogWarning(
                    $"[DEPOSIT SYSTEM] FAILED | Player has no gifts | ClientId={clientId}"
                );
                return false;
            }

            Debug.Log(
                $"[DEPOSIT SYSTEM] CarryState validated | " +
                $"ClientId={clientId} | " +
                $"GiftCount={carryState.Count}"
            );

            List<DepositedGift> depositedGifts = new();

            foreach (CarriedGift gift in carryState.Gifts)
            {
                if (gift == null)
                {
                    Debug.LogWarning("[DEPOSIT SYSTEM] Skipping null carried gift");
                    continue;
                }

                Debug.Log(
                    $"[DEPOSIT SYSTEM] Depositing gift | " +
                    $"GiftId={gift.GiftId} | " +
                    $"Type={gift.GiftType}"
                );

                DepositedGift depositedGift =
                    new(gift.GiftId, gift.GiftType);

                depositedGifts.Add(depositedGift);
            }

            if (depositedGifts.Count == 0)
            {
                Debug.LogWarning(
                    $"[DEPOSIT SYSTEM] FAILED | No valid gifts to deposit | ClientId={clientId}"
                );
                return false;
            }

            depositResult = new DepositResult(
                clientId,
                santaBase.BaseId,
                depositedGifts.ToArray()
            );

            Debug.Log(
                $"[DEPOSIT SYSTEM] DepositResult created | " +
                $"ClientId={clientId} | " +
                $"BaseId={santaBase.BaseId} | " +
                $"DepositedCount={depositedGifts.Count}"
            );

            if (!playerCarrySystem.ClearCarryState(clientId))
            {
                Debug.LogError(
                    $"[DEPOSIT SYSTEM] FAILED | Could not clear CarryState | ClientId={clientId}"
                );

                depositResult = null;
                return false;
            }

            Debug.Log(
                $"[DEPOSIT SYSTEM] SUCCESS | " +
                $"ClientId={clientId} | " +
                $"BaseId={santaBase.BaseId} | " +
                $"DepositedCount={depositedGifts.Count} | " +
                $"RemainingCarryCount={carryState.Count}"
            );

            return true;
        }
    }
}
