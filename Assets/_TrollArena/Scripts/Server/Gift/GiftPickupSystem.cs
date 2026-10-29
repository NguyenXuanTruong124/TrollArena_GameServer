using System;
using TrollArena.Server.Room;
using TrollArena.Server.Session;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class GiftPickupSystem : MonoBehaviour
    {
        [SerializeField] private PlayerSessionManager playerSessionManager;
        [SerializeField] private ScoringGiftSpawnSystem giftSpawnSystem;
        [SerializeField] private float pickupDistance = 5f;
        [SerializeField] private PlayerCarrySystem playerCarrySystem;
        [SerializeField] private RoomManager roomManager;

        public bool TryPickUp(
            int giftInstanceId,
            ulong clientId,
            out PlayerCarrySnapshot playerCarrySnapshot)
        {
            return TryPickUp(giftInstanceId, clientId, pickupDistance, out playerCarrySnapshot);
        }
        public bool TryPickUp(
            int giftInstanceId,
            ulong clientId,
            float maxPickupDistance,
            out PlayerCarrySnapshot playerCarrySnapshot,
            bool horizontalOnly = false)
        {
            playerCarrySnapshot = default;

            if (playerSessionManager == null || giftSpawnSystem == null || playerCarrySystem == null) return false;

            if (maxPickupDistance <= 0f) return false;

            if (!playerSessionManager.TryGetSession(clientId, out PlayerSession session)) return false;

            if (session.PlayerObject == null || !session.PlayerObject.IsSpawned) return false;

            NetworkPlayerState playerState = session.PlayerObject.GetComponent<NetworkPlayerState>();

            if (playerState == null || !playerState.IsAlive.Value) return false;

            if (!giftSpawnSystem.TryGetActiveGift(giftInstanceId, out NetworkScoringGift gift)) return false;
            if (roomManager == null)
                return false;

            if (!roomManager.TryGetRoomByClientId(clientId, out GameRoom room))
                return false;

            if (!giftSpawnSystem.IsGiftInRoom(giftInstanceId, room.RoomId))
                return false;

            Vector3 playerPosition = session.PlayerObject.transform.position;
            Vector3 giftPosition = gift.transform.position;

            float horizontalDistance = Vector2.Distance(new Vector2(playerPosition.x, playerPosition.z), new Vector2(giftPosition.x, giftPosition.z));

            float verticalDistance = Mathf.Abs(playerPosition.y - giftPosition.y);

            if (horizontalDistance > maxPickupDistance) return false;

            if (verticalDistance > 2f) return false;

            float distance;

            if (horizontalOnly)
            {
                float heightDifference = Mathf.Abs(playerPosition.y - giftPosition.y);

                if (heightDifference > 2f) return false;

                distance = Vector2.Distance(new Vector2(playerPosition.x, playerPosition.z), new Vector2(giftPosition.x, giftPosition.z));
            }
            else
            {
                distance = Vector3.Distance(playerPosition, giftPosition);
            }

            if (distance > maxPickupDistance) return false;

            CarriedGift carriedGift = new CarriedGift(gift.GiftInstanceId.Value, gift.GiftType.Value, gift.Weight.Value );

            if (!playerCarrySystem.TryAddGift(clientId, carriedGift)) return false;

            if (!giftSpawnSystem.RemoveActiveGift(giftInstanceId))
            {
                Debug.LogError(
                    $"[GIFT PICKUP] Failed to remove Gift={giftInstanceId}"
                );
                return false;
            }

            if (gift.IsSpawned) gift.NetworkObject.Despawn();

            if (!playerCarrySystem.TryCreateSnapshot(clientId, out playerCarrySnapshot)) return false;
            return true;
        }
    }
}
