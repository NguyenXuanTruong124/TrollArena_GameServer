using TrollArena.Server.Gift;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

public class PlayerDeathDropHandler : MonoBehaviour
{
    [SerializeField] private PlayerCarrySystem carrySystem;
    [SerializeField] private ScoringGiftSpawnSystem giftSpawnSystem;
    [SerializeField] private PlayerSessionManager sessionManager;
    [SerializeField] private GiftNetworkHandler giftNetworkHandler;

    public void HandlePlayerDeath(ulong clientId)
    {
        Debug.Log($"[RESPAWN] Death received: {clientId}");
        if (carrySystem == null || giftSpawnSystem == null || sessionManager == null) return;

        if (!sessionManager.TryGetSession(clientId, out var session)) return;

        if (session.PlayerObject == null) return;

        Vector3 deathPosition = session.PlayerObject.transform.position;

        giftNetworkHandler?.CancelDeposit(clientId);
        int count = carrySystem.DropAllGifts(clientId, deathPosition, giftSpawnSystem);
        //GiftNetworkBridge giftNetworkBridge = session.PlayerObject.GetComponent<GiftNetworkBridge>();
        giftNetworkHandler?.SyncPlayerCarryAfterDeath(clientId);

        Debug.Log(
            $"[DEATH DROP] Client={clientId}, Dropped={count}"
        );
    }
}