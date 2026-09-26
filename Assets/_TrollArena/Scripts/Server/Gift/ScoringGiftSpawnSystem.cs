using System.Collections.Generic;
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
        [SerializeField] private Transform[] spawnPoints;
        private Dictionary<int, NetworkScoringGift> activeGifts;
        [SerializeField] private int initialGiftCount = 4;
        private int nextGiftInstanceId = 1;
        private List<ScoringGiftType> typeList = new();
        private int nextGiftType = 0;
        private bool initialGift;
        private void OnEnable()
        {
            if (roomManager != null) 
            {
                roomManager.RoomStateChanged += HandleSpawnGift;
            }
            activeGifts = new();
            typeList.Add(ScoringGiftType.EDUCATION_BOOK);
            typeList.Add(ScoringGiftType.FOOD);
            typeList.Add(ScoringGiftType.WINTER_CLOTHES_BOX);
            typeList.Add(ScoringGiftType.NOTEBOOK_PACKAGE);
            typeList.Add(ScoringGiftType.MEDICAL_SUPPLIES);
            typeList.Add(ScoringGiftType.TOY);
        }

        private void OnDisable()
        {
            if(roomManager != null)
            {
                roomManager.RoomStateChanged -= HandleSpawnGift;
            }
            typeList.Clear();
            activeGifts.Clear();
            nextGiftType = 0;
            initialGift = false;
        }

        private void HandleSpawnGift(GameRoom room)
        {
            if(room == null) return;
            if (room.RoomState == RoomState.ENDED)
            {
                nextGiftInstanceId = 1;
                foreach(NetworkScoringGift giftSpawned in activeGifts.Values) 
                {
                    if (giftSpawned != null && giftSpawned.IsSpawned)
                    {
                        giftSpawned.NetworkObject.Despawn();
                    }
                }
                activeGifts.Clear();
                nextGiftType = 0;
                initialGift = false;
                return;
            }
            if (room.RoomState != RoomState.IN_MATCH) return;
            if(giftPrefab == null) return;
            if(initialGiftCount == 0) return;
            if (initialGift) return;
            if (spawnPoints == null || spawnPoints.Length == 0) return;
            int spawnCount = Mathf.Min(initialGiftCount, spawnPoints.Length);
            for(int i =0; i < spawnCount; i++)
            {
                if (spawnPoints[i] == null) continue;
                NetworkObject giftObject = Instantiate(giftPrefab);
                giftObject.transform.position = spawnPoints[i].position;
                giftObject.transform.rotation = spawnPoints[i].rotation;
                NetworkScoringGift networkScoringGift = giftObject.GetComponent<NetworkScoringGift>();
                if (networkScoringGift == null)
                {
                    Destroy(giftObject);
                    continue;
                }
                networkScoringGift.GiftInstanceId.Value = nextGiftInstanceId;
                networkScoringGift.GiftType.Value = GiftTypeSelection();
                giftObject.Spawn();
                if (giftObject.IsSpawned) activeGifts.Add(nextGiftInstanceId, networkScoringGift);
                nextGiftInstanceId++;
            }
            initialGift = true;
        }

        private ScoringGiftType GiftTypeSelection()
        {
            ScoringGiftType selected = typeList[nextGiftType];
            if(nextGiftType < typeList.Count - 1)
            {
                nextGiftType++;
            } else
            {
                nextGiftType = 0;
            }
            return selected;
        }

        public bool TryGetActiveGift(
            int giftInstanceId,
            out NetworkScoringGift networkScoringGift)
        {
            networkScoringGift = null;
            if (giftInstanceId <= 0) return false;
            if(activeGifts == null) return false;
            if(!activeGifts.TryGetValue(giftInstanceId, out networkScoringGift)) return false;
            if(networkScoringGift == null || !networkScoringGift.IsSpawned) return false;
            return true;
        }

        public bool RemoveActiveGift(
            int giftInstanceId)
        {
            if (giftInstanceId <= 0) return false;
            if (activeGifts == null) return false;
            if(!activeGifts.Remove(giftInstanceId)) return false;
            return true;
        }
    }
}
