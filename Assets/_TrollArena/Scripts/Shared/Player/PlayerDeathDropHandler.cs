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
        if (carrySystem == null || giftSpawnSystem == null) return;
        var rooms = TrollArena.Server.Room.RoomManager.Instance;
        if (rooms == null || !rooms.TryResolveParticipant(clientId, out var room, out var participant) ||
            room.RoomState != TrollArena.Shared.Room.RoomState.IN_MATCH ||
            participant.ConnectionState == TrollArena.Server.Room.PlayerConnectionState.PermanentlyRemoved ||
            participant.PlayerObject == null || !participant.PlayerObject.IsSpawned) return;
        var state = participant.PlayerObject.GetComponent<NetworkPlayerState>();
        if (state == null || state.IsAlive.Value) return;
        clientId = participant.GameplayClientId;
        Vector3 deathPosition = participant.PlayerObject.transform.position;

        giftNetworkHandler?.CancelDeposit(clientId);
        int count = carrySystem.DropAllGifts(clientId, deathPosition, giftSpawnSystem);
        //GiftNetworkBridge giftNetworkBridge = session.PlayerObject.GetComponent<GiftNetworkBridge>();
        giftNetworkHandler?.SyncPlayerCarryAfterDeath(clientId);

        Debug.Log(
            $"[DEATH DROP] Client={clientId}, Dropped={count}"
        );
    }
}
