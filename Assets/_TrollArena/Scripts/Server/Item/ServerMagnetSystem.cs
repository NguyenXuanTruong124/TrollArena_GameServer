using System;
using System.Collections.Generic;
using TrollArena.Server.Gift;
using TrollArena.Shared.Combat;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Item
{
    public class ServerMagnetSystem : MonoBehaviour
    {
        [Header("Magnet Settings")]
        [SerializeField] private float duration = 5f;
        [SerializeField] private float radius = 6f;
        [SerializeField] private float pullSpeed = 8f;
        [SerializeField] private float pickupDistance = 1.2f;

        [Header("Dependencies")]
        [SerializeField] private ScoringGiftSpawnSystem giftSpawnSystem;
        [SerializeField] private GiftPickupSystem giftPickupSystem;
        [SerializeField] private GiftNetworkBridge giftNetworkBridge;

        [Header("Magnet Animation")]
        [SerializeField] private string magnetAnimationParameter = "IsUsingMagnet";
        public bool MagnetActive => isActive;
        public event Action MagnetFinished;
        private NetworkPlayerState playerState;
        private static readonly Dictionary<int, ServerMagnetSystem> giftClaims = new();
        public static bool IsGiftClaimed(int giftInstanceId)
        {
            return giftClaims.ContainsKey(giftInstanceId);
        }
        private bool isActive;
        private float remainingTime;
        private NetworkObject networkObject;
        private NetworkManager networkManager;

        private bool IsServer => networkManager != null && networkManager.IsServer;

        private bool IsSpawned => networkObject != null && networkObject.IsSpawned;

        private ulong OwnerClientId => networkObject != null ? networkObject.OwnerClientId : 0;
        public void ServerInitialize(
            ScoringGiftSpawnSystem spawnSystem,
            GiftPickupSystem pickupSystem,
            GiftNetworkBridge bridge)
        {
            if (networkManager == null) networkManager = NetworkManager.Singleton;
            if (!IsServer) return;
            giftSpawnSystem = spawnSystem;
            giftPickupSystem = pickupSystem;
            giftNetworkBridge = bridge;
        }
        private void Awake()
        {
            playerState = GetComponent<NetworkPlayerState>();
            networkObject = GetComponent<NetworkObject>();
        }
        private void Start()
        {
            networkManager = NetworkManager.Singleton;
        }
        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned || !isActive)
                return;

            if (playerState == null || !playerState.IsAlive.Value)
            {
                ServerStopMagnet();
                return;
            }

            remainingTime -= Time.fixedDeltaTime;

            if (remainingTime <= 0f)
            {
                ServerStopMagnet();
                return;
            }

            ServerFindNearbyGifts();
        }
        private void ServerStopMagnet()
        {
            if (!IsServer || !isActive) return;

            isActive = false;
            remainingTime = 0f;
            if (playerState != null && playerState.IsSpawned)
            {
                playerState.IsUsingMagnet.Value = false;
                playerState.MagnetEndTime.Value = 0;
                playerState.MagnetDuration.Value = 0;
            }
            //IsMagnetActive.Value = false;
            ServerReleaseClaims();
            MagnetFinished?.Invoke();
            Debug.Log("[MAGNET] Stopped");
        }
        public void ServerCancelMagnet()
        {
            ServerStopMagnet();
        }
        private bool ServerTryClaimGift(NetworkScoringGift gift)
        {
            int giftId = gift.GiftInstanceId.Value;

            if (giftClaims.TryGetValue(giftId, out ServerMagnetSystem owner))
            {
                return owner == this;
            }

            giftClaims.Add(giftId, this);
            return true;
        }

        public bool ServerActivateMagnet()
        {
            if (!IsServer || !IsSpawned)
                return false;

            if (playerState == null || !playerState.IsAlive.Value)
                return false;

            if (giftSpawnSystem == null ||
                giftPickupSystem == null ||
                giftNetworkBridge == null ||
                !giftNetworkBridge.IsSpawned)
            {
                return false;
            }
            if (isActive || duration <= 0f) return false;
            //if (isActive) return false;
            isActive = true;
            remainingTime = duration;
            playerState.MagnetDuration.Value = duration;
            playerState.MagnetEndTime.Value = networkManager.ServerTime.Time + duration;
            playerState.IsUsingMagnet.Value = true;
            //IsMagnetActive.Value = true;
            NetworkCombatAudio audio = GetComponent<NetworkCombatAudio>();
            audio?.ServerPlaySound(
                CombatSoundType.MagnetActivate,
                transform.position
            );
            Debug.Log(
                $"[MAGNET] Activated | " +
                $"Player={OwnerClientId} | " +
                $"Duration={duration}s | Radius={radius}"
            );

            return true;
        }

        private void ServerFindNearbyGifts()
        {
            if (!IsServer || !isActive || giftSpawnSystem == null)
                return;

            Vector3 playerPosition = transform.position;

            foreach (NetworkScoringGift gift in giftSpawnSystem.GetActiveGifts())
            {
                if (gift == null || !gift.IsSpawned) continue;

                Vector3 giftPosition = gift.transform.position;
                float heightDifference = Mathf.Abs(playerPosition.y - giftPosition.y);

                if (heightDifference > 2f) continue;

                float distance = GetHorizontalDistance(playerPosition, giftPosition);

                if (distance > radius) continue;

                if (!ServerTryClaimGift(gift)) continue;

                ServerPullGift(gift);

                float distanceAfterPull = GetHorizontalDistance(transform.position, gift.transform.position);

                if (distanceAfterPull <= pickupDistance)
                {
                    ServerTryPickupGift(gift);
                }
            }
        }

        private void ServerPullGift(NetworkScoringGift gift)
        {
            if (!IsServer || gift == null || !gift.IsSpawned) return;

            Vector3 targetPosition = transform.position;
            Vector3 currentPosition = gift.transform.position;

            targetPosition.y = currentPosition.y;

            gift.transform.position = Vector3.MoveTowards(currentPosition, targetPosition, pullSpeed * Time.fixedDeltaTime);
        }

        private void ServerReleaseClaims()
        {
            List<int> releasedIds = new();

            foreach (var pair in giftClaims)
            {
                if (pair.Value == this)
                    releasedIds.Add(pair.Key);
            }

            foreach (int giftId in releasedIds)
            {
                giftClaims.Remove(giftId);
            }
        }

        private void ServerTryPickupGift(NetworkScoringGift gift)
        {
            if (!IsServer || gift == null || !gift.IsSpawned) return;

            int giftId = gift.GiftInstanceId.Value;

            bool success = giftPickupSystem.TryPickUp(giftId, OwnerClientId, pickupDistance, out _, horizontalOnly: true);

            if (!success) return;

            giftClaims.Remove(giftId);

            Debug.Log(
                $"[MAGNET] Pickup success | " +
                $"Player={OwnerClientId} | Gift={giftId}"
            );
        }

        private float GetHorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;

            return Vector3.Distance(a, b);
        }
        private void OnDisable()
        {
            CleanupMagnet();
        }

        private void OnDestroy()
        {
            CleanupMagnet();
        }

        private void CleanupMagnet()
        {
            if (!isActive) return;

            isActive = false;
            remainingTime = 0f;

            if (IsServer && playerState != null && playerState.IsSpawned)
            {
                playerState.IsUsingMagnet.Value = false;
                playerState.MagnetEndTime.Value = 0;
                playerState.MagnetDuration.Value = 0;
            }

            ServerReleaseClaims();
            MagnetFinished?.Invoke();
        }
    }
}
