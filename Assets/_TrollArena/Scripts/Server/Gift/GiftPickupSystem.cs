using System;
using TrollArena.Server.Room;
using System.Collections.Generic;
using TrollArena.Server.Session;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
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
        private readonly HashSet<int> committingGiftIds = new();
        private readonly Dictionary<int, PickupPublication> pendingPublications = new();
        private const int MaxPublicationAttempts = 4;
        private const float PublicationRetryInterval = 1f;
        private float nextPublicationRetry;
        private GiftNetworkBridge publicationBridge;

        private sealed class PickupPublication
        {
            public int GiftId;
            public ulong ClientId;
            public NetworkScoringGift Gift;
            public ulong NetworkObjectId;
            public NetworkObject Player;
            public GameRoom Room;
            public string MatchSessionId;
            public bool WeightPending = true;
            public bool DespawnPending = true;
            public bool SnapshotPending = true;
            public int Attempts;
            public float RetryAt;
        }
        public bool IsGiftPickupBusy(int giftInstanceId)
        {
            return committingGiftIds.Contains(giftInstanceId) || pendingPublications.ContainsKey(giftInstanceId);
        }
        public bool TryBeginPickup(int giftInstanceId, ulong clientId)
        {
            if (!TryGetPickupContext(giftInstanceId, clientId, pickupDistance, false,
                    out PlayerSession session, out NetworkScoringGift gift)) return false;
            NetworkPlayerPickupController controller =
                session.PlayerObject.GetComponent<NetworkPlayerPickupController>();
            return controller != null
                && controller.ServerTryBeginGiftPickup(giftInstanceId, gift.NetworkObject);
        }

        public bool TryPickUp(
            int giftInstanceId,
            ulong clientId,
            out PlayerCarrySnapshot playerCarrySnapshot)
        {
            return TryCommitPickup(giftInstanceId, clientId, pickupDistance,
                out playerCarrySnapshot, false, requireAnimatedCompletion: true);
        }
        public bool TryPickUp(
            int giftInstanceId,
            ulong clientId,
            float maxPickupDistance,
            out PlayerCarrySnapshot playerCarrySnapshot,
            bool horizontalOnly = false)
        {
            // This overload is the server Magnet's intentional instant path.
            return TryCommitPickup(giftInstanceId, clientId, maxPickupDistance,
                out playerCarrySnapshot, horizontalOnly, requireAnimatedCompletion: false);
        }

        private bool TryCommitPickup(int giftInstanceId, ulong clientId, float maxPickupDistance,
            out PlayerCarrySnapshot playerCarrySnapshot, bool horizontalOnly, bool requireAnimatedCompletion)
        {
            playerCarrySnapshot = default;
            // A transaction guard, not a reservation during the pickup animation.
            if (!committingGiftIds.Add(giftInstanceId)) return false;
            try
            {
                if (!TryGetPickupContext(giftInstanceId, clientId, maxPickupDistance, horizontalOnly,
                        out PlayerSession session, out NetworkScoringGift gift)) return false;

                if (requireAnimatedCompletion)
                {
                    NetworkPlayerPickupController controller =
                        session.PlayerObject.GetComponent<NetworkPlayerPickupController>();
                    if (controller == null ||
                        !controller.ServerTryConsumeGiftPickupCompletion(giftInstanceId, gift)) return false;
                }

                CarriedGift carriedGift = new CarriedGift(
                    gift.GiftInstanceId.Value, gift.GiftType.Value, gift.Weight.Value);
                // Allocate recovery state before changing either authoritative store.
                if (!roomManager.TryGetRoomByClientId(clientId, out GameRoom room)) return false;
                var publication = new PickupPublication
                {
                    GiftId = giftInstanceId, ClientId = clientId, Gift = gift,
                    NetworkObjectId = gift.NetworkObjectId, Player = session.PlayerObject,
                    Room = room, MatchSessionId = room.MatchSessionId
                };
                if (!playerCarrySystem.TryAddGiftForPickup(clientId, carriedGift,
                        () => giftSpawnSystem.RemoveActiveGift(giftInstanceId))) return false;

                pendingPublications[giftInstanceId] = publication;
                TryPublishPickup(publication, out playerCarrySnapshot);
                // True means the authoritative pickup committed, irrespective of publication.
                return true;
            }
            finally
            {
                committingGiftIds.Remove(giftInstanceId);
            }
        }

        private void TryPublishPickup(PickupPublication publication, out PlayerCarrySnapshot snapshot)
        {
            snapshot = default;
            publication.Attempts++;
            publication.RetryAt = Time.unscaledTime + PublicationRetryInterval;

            // Despawn is independent of the recipient's lifetime; never target a reused spawn.
            if (publication.DespawnPending)
            {
                try
                {
                    NetworkScoringGift gift = publication.Gift;
                    if (gift != null && gift.IsSpawned)
                    {
                        if (gift.NetworkObjectId != publication.NetworkObjectId
                            || gift.GiftInstanceId.Value != publication.GiftId)
                            Debug.LogError($"[PICKUP PUBLICATION] Spawn changed; skipped despawn | Gift={publication.GiftId}");
                        else gift.NetworkObject.Despawn();
                    }
                    publication.DespawnPending = false;
                }
                catch (Exception exception) { LogPublicationFailure(publication, "despawn", exception); }
            }

            bool sameRecipient = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer
                && NetworkManager.Singleton.ConnectedClients.ContainsKey(publication.ClientId)
                && playerSessionManager.TryGetSession(publication.ClientId, out PlayerSession session)
                && session?.PlayerObject != null && session.PlayerObject.IsSpawned
                && session.PlayerObject == publication.Player
                && session.PlayerObject.OwnerClientId == publication.ClientId
                && roomManager.TryGetRoomByClientId(publication.ClientId, out GameRoom room)
                && ReferenceEquals(room, publication.Room) && room.MatchSessionId == publication.MatchSessionId
                && room.RoomState == RoomState.IN_MATCH;
            if (!sameRecipient)
            {
                // Never publish into a replacement player or a subsequent match.
                publication.WeightPending = false;
                publication.SnapshotPending = false;
            }
            if (publication.WeightPending)
            {
                try
                {
                    playerCarrySystem.RefreshCarryWeight(publication.ClientId);
                    publication.WeightPending = false;
                }
                catch (Exception exception) { LogPublicationFailure(publication, "carry weight", exception); }
            }
            if (publication.SnapshotPending)
            {
                try
                {
                    // Rebuild from current carry: a later drop/deposit must not be undone in UI.
                    if (!playerCarrySystem.TryCreateSnapshot(publication.ClientId, out snapshot))
                        throw new InvalidOperationException("Carry snapshot unavailable after committed pickup.");
                    if (publicationBridge == null || !publicationBridge.IsServer || !publicationBridge.IsSpawned)
                        publicationBridge = FindFirstObjectByType<GiftNetworkBridge>();
                    GiftNetworkBridge bridge = publicationBridge;
                    if (bridge == null || !bridge.IsServer || !bridge.IsSpawned)
                        throw new InvalidOperationException("No active server GiftNetworkBridge.");
                    bridge.SyncCarrySnapshotRpc(snapshot,
                        bridge.RpcTarget.Single(publication.ClientId, RpcTargetUse.Temp));
                    publication.SnapshotPending = false;
                }
                catch (Exception exception) { LogPublicationFailure(publication, "carry snapshot/notification", exception); }
            }

            if (!publication.WeightPending && !publication.DespawnPending && !publication.SnapshotPending)
                pendingPublications.Remove(publication.GiftId);
            else if (publication.Attempts >= MaxPublicationAttempts)
            {
                pendingPublications.Remove(publication.GiftId);
                Debug.LogError($"[PICKUP PUBLICATION] Recovery exhausted; authoritative pickup retained | Client={publication.ClientId} | Gift={publication.GiftId} | Weight={publication.WeightPending} | Despawn={publication.DespawnPending} | Snapshot={publication.SnapshotPending}");
            }
        }

        private static void LogPublicationFailure(PickupPublication publication, string stage, Exception exception)
        {
            if (publication.Attempts == 1)
                Debug.LogError($"[PICKUP PUBLICATION] Committed pickup; recovery scheduled | Client={publication.ClientId} | Gift={publication.GiftId} | Stage={stage} | {exception}");
        }

        private void Update()
        {
            if (pendingPublications.Count == 0 || Time.unscaledTime < nextPublicationRetry) return;
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;
            nextPublicationRetry = Time.unscaledTime + PublicationRetryInterval;
            foreach (PickupPublication publication in new List<PickupPublication>(pendingPublications.Values))
            {
                if (Time.unscaledTime >= publication.RetryAt) TryPublishPickup(publication, out _);
            }
        }

        private void OnDisable()
        {
            if (pendingPublications.Count > 0)
                Debug.LogWarning($"[PICKUP PUBLICATION] Component disabled; abandoning {pendingPublications.Count} recovery records. Authoritative pickups retained.");
            pendingPublications.Clear();
        }

        private bool TryGetPickupContext(int giftInstanceId, ulong clientId, float maxPickupDistance,
            bool horizontalOnly, out PlayerSession session, out NetworkScoringGift gift)
        {
            session = null;
            gift = null;
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return false;

            if (playerSessionManager == null || giftSpawnSystem == null || playerCarrySystem == null) return false;

            if (maxPickupDistance <= 0f) return false;

            if (!playerSessionManager.TryGetSession(clientId, out session)) return false;

            if (session.PlayerObject == null || !session.PlayerObject.IsSpawned) return false;
            if (session.PlayerObject.OwnerClientId != clientId) return false;

            NetworkPlayerState playerState = session.PlayerObject.GetComponent<NetworkPlayerState>();

            if (playerState == null || !playerState.IsAlive.Value
                || playerState.IsActionDisabled || playerState.IsInForcedMovement) return false;

            if (!giftSpawnSystem.TryGetActiveGift(giftInstanceId, out gift)) return false;
            if (roomManager == null)
                return false;

            if (!roomManager.TryGetRoomByClientId(clientId, out GameRoom room))
                return false;
            if (room == null || room.RoomState != RoomState.IN_MATCH) return false;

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

            return true;
        }
    }
}
