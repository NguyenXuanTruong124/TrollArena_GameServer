using System;
using TrollArena.Shared.Item;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class NetworkPlayerPickupController : NetworkBehaviour
    {
        [SerializeField] private float itemPickupDistance = 2.5f;
        [SerializeField] private float giftPickupDistance = 5f;
        [SerializeField] private float pickupTimeout = 2f;
        [SerializeField] private float minimumPickupDelay = 0.15f;

        public static event Action<ulong, NetworkObjectReference>
            ServerItemPickupCompleted;

        public static event Action<ulong, int>
            ServerGiftPickupCompleted;

        public event Action PickupAnimationRequested;
        public event Action PickupCancelled;

        private enum PickupType
        {
            None,
            Item,
            Gift
        }

        private PickupType pendingType;
        private NetworkObjectReference pendingObject;
        private int pendingGiftId;
        private float startedAt;

        private NetworkPlayerState playerState;

        private void Awake()
        {
            playerState = GetComponent<NetworkPlayerState>();
        }

        private bool CanPickup()
        {
            return playerState != null
                   && playerState.IsAlive.Value
                   && !playerState.IsStunned.Value
                   && !playerState.IsInForcedMovement;
        }

        private void Update()
        {
            if (!IsServer || pendingType == PickupType.None)
                return;

            if (!CanPickup() ||
                Time.time - startedAt > pickupTimeout)
            {
                CancelPending();
            }
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void BeginItemPickupRpc(
            NetworkObjectReference itemReference)
        {
            if (!CanPickup() || pendingType != PickupType.None)
                return;

            if (!itemReference.TryGet(out NetworkObject item))
                return;

            if (!item.IsSpawned)
                return;
            if (item.GetComponent<NetworkAutoPickup>() != null) return;
            if (Vector3.Distance(
                    transform.position,
                    item.transform.position) > itemPickupDistance)
                return;

            pendingType = PickupType.Item;
            pendingObject = itemReference;
            startedAt = Time.time;

            PlayPickupRpc();
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void BeginGiftPickupRpc(
            int giftId,
            NetworkObjectReference giftReference)
        {
            if (!CanPickup() ||
                pendingType != PickupType.None ||
                giftId <= 0)
                return;

            if (!giftReference.TryGet(out NetworkObject gift))
                return;

            if (!gift.IsSpawned)
                return;

            if (Vector3.Distance(
                    transform.position,
                    gift.transform.position) > giftPickupDistance)
                return;

            pendingType = PickupType.Gift;
            pendingObject = giftReference;
            pendingGiftId = giftId;
            startedAt = Time.time;

            PlayPickupRpc();
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayPickupRpc()
        {
            PickupAnimationRequested?.Invoke();
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void CompletePickupRpc()
        {
            if (pendingType == PickupType.None)
                return;

            float elapsed = Time.time - startedAt;

            if (!CanPickup() ||
                elapsed < minimumPickupDelay ||
                elapsed > pickupTimeout)
            {
                CancelPending();
                return;
            }

            if (!pendingObject.TryGet(out NetworkObject obj) ||
                !obj.IsSpawned)
            {
                CancelPending();
                return;
            }

            float maxDistance = pendingType == PickupType.Item
                ? itemPickupDistance
                : giftPickupDistance;

            if (Vector3.Distance(
                    transform.position,
                    obj.transform.position) > maxDistance)
            {
                CancelPending();
                return;
            }

            if (pendingType == PickupType.Item)
            {
                Debug.Log(
        $"[PICKUP SERVER] Completing Item | Client={OwnerClientId}"
    );
                ServerItemPickupCompleted?.Invoke(
                    OwnerClientId, pendingObject);
            }
            else
            {
                ServerGiftPickupCompleted?.Invoke(
                    OwnerClientId, pendingGiftId);
            }

            ClearPending();
        }

        private void CancelPending()
        {
            ClearPending();
            CancelPickupRpc();
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void CancelPickupRpc()
        {
            PickupCancelled?.Invoke();
        }

        private void ClearPending()
        {
            pendingType = PickupType.None;
            pendingObject = default;
            pendingGiftId = 0;
            startedAt = 0f;
        }

        public override void OnNetworkDespawn()
        {
            ClearPending();
            base.OnNetworkDespawn();
        }
    }
}