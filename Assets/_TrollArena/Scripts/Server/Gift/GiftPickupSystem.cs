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

        public bool TryPickUp(
            int giftInstanceId,
            ulong clientId)
        {
            Debug.Log(
       $"[GIFT PICKUP] Request GiftId={giftInstanceId}, ClientId={clientId}"
   );

            if (playerSessionManager == null)
            {
                Debug.LogError("[GIFT PICKUP] PlayerSessionManager null");
                return false;
            }
            if (giftSpawnSystem == null)
            {
                Debug.LogError("[GIFT PICKUP] GiftSpawnSystem null");
                return false;
            }
            if (!playerSessionManager.TryGetSession(clientId, out PlayerSession session))
            {
                Debug.Log(
                    $"Player session can not find");
                return false;
            }
            if (session.PlayerObject == null)
            {
                Debug.LogWarning("[GIFT PICKUP] PlayerObject null");
                return false;
            }
            if (!session.PlayerObject.IsSpawned)
            {
                Debug.LogWarning("[GIFT PICKUP] PlayerObject not spawned");
                return false;
            }
            if (!giftSpawnSystem.TryGetActiveGift(giftInstanceId, out NetworkScoringGift networkScoringGift))
            {
                Debug.LogWarning(
            $"[GIFT PICKUP] Active gift not found. GiftId={giftInstanceId}"
        );
                return false;
            }
            float distance = Vector3.Distance(session.PlayerObject.transform.position, networkScoringGift.transform.position);
            Debug.Log(
        $"[GIFT PICKUP] " +
        $"PlayerPos={session.PlayerObject.transform.position} | " +
        $"GiftPos={networkScoringGift.transform.position} | " +
        $"Distance={distance:F2} | " +
        $"Allowed={pickupDistance:F2}"
    );
            if (distance <= pickupDistance)
            {
                if (!giftSpawnSystem.RemoveActiveGift(giftInstanceId))
                {
                    Debug.LogWarning(
            $"[GIFT PICKUP] Failed to remove GiftId={giftInstanceId}"
        );
                    return false;
                }
                Debug.Log(
        $"[GIFT PICKUP] Removed GiftId={giftInstanceId} from active gifts"
    );

                if (networkScoringGift.IsSpawned)
                {
                    Debug.Log(
            $"[GIFT PICKUP] Despawning GiftId={giftInstanceId}"
        );

                    networkScoringGift.NetworkObject.Despawn();
                }
            }
            else 
            {
                Debug.Log(
                $"So far to pickup");
                return false;
            }
            return true;
        }
    }
}
