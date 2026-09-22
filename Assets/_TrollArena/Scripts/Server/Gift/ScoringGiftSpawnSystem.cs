using TrollArena.Server.Room;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class ScoringGiftSpawnSystem : MonoBehaviour
    {
        [SerializeField] private RoomManager roomManager;
        [SerializeField] private NetworkObject giftPrefab;
        [SerializeField] private Transform testSpawnPoint;
        private NetworkObject giftSpawned;
        private int nextGiftInstanceId = 1;
        private void OnEnable()
        {
            if (roomManager != null) 
            {
                roomManager.RoomStateChanged += HandleSpawnGift;
            }
        }

        private void OnDisable()
        {
            if(roomManager != null)
            {
                roomManager.RoomStateChanged -= HandleSpawnGift;
            }
        }

        private void HandleSpawnGift(GameRoom room)
        {
            if(room == null) return;
            if (room.RoomState == RoomState.ENDED)
            {
                nextGiftInstanceId = 1;
                if (giftSpawned != null && giftSpawned.IsSpawned) {
                    giftSpawned.Despawn();
                }
                giftSpawned = null;
                return;
            }
            if (room.RoomState != RoomState.IN_MATCH) return;
            if (testSpawnPoint == null) return;
            if(giftPrefab == null) return;
            if (giftSpawned != null) return;
            NetworkObject giftObject = Instantiate(giftPrefab);
            giftObject.transform.position = testSpawnPoint.position;
            giftObject.transform.rotation = testSpawnPoint.rotation;
            NetworkScoringGift networkScoringGift = giftObject.GetComponent<NetworkScoringGift>();
            if(networkScoringGift == null)
            {
                Destroy(giftObject);
                return;
            }
            networkScoringGift.GiftInstanceId.Value = nextGiftInstanceId;
            networkScoringGift.GiftType.Value = ScoringGiftType.EDUCATION_BOOK;
            giftObject.Spawn();
            giftSpawned = giftObject;
            nextGiftInstanceId++;
        }
    }
}
