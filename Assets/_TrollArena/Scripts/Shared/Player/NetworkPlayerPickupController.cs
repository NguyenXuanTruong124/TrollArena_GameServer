using System;
using TrollArena.Shared.Item;
using TrollArena.Shared.Gift;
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
        private NetworkScoringGift pendingGift;
        private NetworkScoringGift completingGift;
        private bool stateCallbacksRegistered;

        private void Awake()
        {
            playerState = GetComponent<NetworkPlayerState>();
        }
        public bool IsGiftPickupPending(int giftInstanceId)
        {
            if (!IsServer || !IsSpawned || giftInstanceId <= 0)
                return false;

            bool isPending =
                pendingType == PickupType.Gift &&
                pendingGiftId == giftInstanceId;

            bool isCompleting =
                completingGift != null &&
                completingGift.GiftInstanceId.Value == giftInstanceId;

            return isPending || isCompleting;
        }

        public bool IsItemPickupPending(NetworkObject item)
        {
            if (!IsServer || !IsSpawned ||
                item == null || !item.IsSpawned)
            {
                return false;
            }

            if (pendingType != PickupType.Item)
                return false;

            return pendingObject.TryGet(out NetworkObject target)
                   && target == item;
        }
        private bool CanPickup()
        {
            return playerState != null
                   && !(GetComponent<NetworkPlayerMovement>()?.ConnectionInputSuspended ?? false)
                   && playerState.IsAlive.Value
                   && !playerState.IsActionDisabled
                   && !playerState.IsInForcedMovement;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (!IsServer || stateCallbacksRegistered || playerState == null) return;
            playerState.IsAlive.OnValueChanged += HandleEligibilityChanged;
            playerState.IsStunned.OnValueChanged += HandleEligibilityChanged;
            playerState.IsThunderShocked.OnValueChanged += HandleEligibilityChanged;
            playerState.MovementPhase.OnValueChanged += HandleMovementPhaseChanged;
            stateCallbacksRegistered = true;
        }

        private void HandleEligibilityChanged(bool previous, bool current)
        {
            if (pendingType == PickupType.Gift && !CanPickup()) CancelPending();
        }

        private void HandleMovementPhaseChanged(ForcedMovementPhase previous, ForcedMovementPhase current)
        {
            if (pendingType == PickupType.Gift && !CanPickup()) CancelPending();
        }

        private void Update()
        {
            if (!IsServer || pendingType == PickupType.None)
                return;

            if (!CanPickup() ||
                Time.time - startedAt > pickupTimeout)
            {
                CancelPending();
                return;
            }

            if (pendingType == PickupType.Gift)
            {
                if (!IsPendingGiftValid())
                {
                    CancelPending();
                    return;
                }

                // Gift completion uses only this attempt's server-side clock.
                if (Time.time - startedAt >= minimumPickupDelay)
                {
                    NetworkScoringGift gift = pendingGift;
                    int giftId = pendingGiftId;
                    ClearPending();
                    completingGift = gift;
                    try
                    {
                        ServerGiftPickupCompleted?.Invoke(OwnerClientId, giftId);
                    }
                    finally
                    {
                        completingGift = null;
                    }
                }
            }
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void BeginItemPickupRpc(
            NetworkObjectReference itemReference, RpcParams rpcParams = default)
        {
            if (!(GetComponent<NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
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
            NetworkObjectReference giftReference, RpcParams rpcParams = default)
        {
            if (!(GetComponent<NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            ServerTryBeginGiftPickup(giftId, giftReference);
        }

        public bool ServerTryBeginGiftPickup(int giftId, NetworkObjectReference giftReference)
        {
            if (!IsServer || !IsSpawned) return false;
            if (!CanPickup() ||
                pendingType != PickupType.None ||
                giftId <= 0)
                return false;

            if (!giftReference.TryGet(out NetworkObject gift))
                return false;

            if (!gift.IsSpawned)
                return false;

            NetworkScoringGift scoringGift = gift.GetComponent<NetworkScoringGift>();
            if (scoringGift == null || scoringGift.GiftInstanceId.Value != giftId)
                return false;

            if (Vector3.Distance(
                    transform.position,
                    gift.transform.position) > giftPickupDistance)
                return false;

            if (Mathf.Abs(transform.position.y - gift.transform.position.y) > 2f)
                return false;

            pendingType = PickupType.Gift;
            pendingObject = giftReference;
            pendingGiftId = giftId;
            pendingGift = scoringGift;
            pendingGift.Despawned += HandlePendingGiftDespawned;
            startedAt = Time.time;

            PlayPickupRpc();
            return true;
        }

        private bool IsPendingGiftValid()
        {
            return IsSpawned && NetworkManager != null
                && NetworkManager.ConnectedClients.ContainsKey(OwnerClientId)
                && pendingGift != null && pendingGift.IsSpawned
                && pendingGift.GiftInstanceId.Value == pendingGiftId
                && pendingObject.TryGet(out NetworkObject obj)
                && obj == pendingGift.NetworkObject
                && Vector3.Distance(transform.position, obj.transform.position) <= giftPickupDistance
                && Mathf.Abs(transform.position.y - obj.transform.position.y) <= 2f;
        }

        private void HandlePendingGiftDespawned()
        {
            if (pendingType == PickupType.Gift) CancelPending();
        }

        public bool ServerTryConsumeGiftPickupCompletion(int giftId, NetworkScoringGift gift)
        {
            if (!IsServer || !IsSpawned || gift == null || completingGift != gift
                || gift.GiftInstanceId.Value != giftId) return false;
            completingGift = null;
            return true;
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayPickupRpc()
        {
            PickupAnimationRequested?.Invoke();
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void CompletePickupRpc(RpcParams rpcParams = default)
        {
            if (!(GetComponent<NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            // Animation events are retained for Items only. A late Gift event
            // must never complete a newer Gift attempt.
            if (!IsServer || pendingType == PickupType.Gift) return;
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
            ClearPending();
        }

        private void CancelPending()
        {
            if (pendingType == PickupType.None) return;
            ClearPending();
            if (IsServer && IsSpawned) CancelPickupRpc();
        }
        public void ServerCancelUncommittedPickup()
        {
            if (IsServer) ClearPending(); // Completing/committed transactions remain intact.
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void CancelPickupRpc()
        {
            PickupCancelled?.Invoke();
        }

        private void ClearPending()
        {
            if (pendingGift != null) pendingGift.Despawned -= HandlePendingGiftDespawned;
            pendingGift = null;
            pendingType = PickupType.None;
            pendingObject = default;
            pendingGiftId = 0;
            startedAt = 0f;
        }

        public override void OnNetworkDespawn()
        {
            if (stateCallbacksRegistered)
            {
                if (playerState != null)
                {
                    playerState.IsAlive.OnValueChanged -= HandleEligibilityChanged;
                    playerState.IsStunned.OnValueChanged -= HandleEligibilityChanged;
                    playerState.IsThunderShocked.OnValueChanged -= HandleEligibilityChanged;
                    playerState.MovementPhase.OnValueChanged -= HandleMovementPhaseChanged;
                }
                stateCallbacksRegistered = false;
            }
            ClearPending();
            completingGift = null;
            base.OnNetworkDespawn();
        }

        private void OnDisable()
        {
            CancelPending();
        }
    }
}
