
using System;
using System.Collections;
using System.Collections.Generic;
using TrollArena.Server.Gift;
using TrollArena.Server.Item;
using TrollArena.Server.Room;
using TrollArena.Shared.Combat;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Item
{
    [RequireComponent(typeof(NetworkPlayerInventory))]
    public class NetworkPlayerItemUse : NetworkBehaviour
    {
        private ulong GameplayOwnerId => RoomManager.Instance?.ResolveCharacter(NetworkObject)?.GameplayClientId ?? OwnerClientId;
        [Header("Bomb")]
        [SerializeField] private NetworkObject bombPrefab;
        [SerializeField] private float bombSpawnDistance = 1.5f;
        [SerializeField] private float bombHoldHeight = 1f;
        [SerializeField] private float bombThrowForce = 10f;
        [SerializeField] private float bombUpwardForce = 3f;

        [Header("Ice Gun")]
        [SerializeField] private NetworkObject iceProjectilePrefab;
        [SerializeField] private float iceGunOriginHeight = 1.2f;
        [SerializeField] private float iceProjectileSpawnDistance = 1f;
        [SerializeField] private float iceProjectileSpeed = 35f;

        [Header("Trap")]
        [SerializeField] private NetworkObject trapPrefab;
        [SerializeField] private float trapPlacementDistance = 3f;
        [SerializeField] private float trapRaycastHeight = 2f;
        [SerializeField] private float trapRaycastDistance = 5f;

        [Header("Banana")]
        [SerializeField] private NetworkObject bananaTrapPrefab;
        [SerializeField] private float bananaPlacementDistance = 2f;
        public GameObject GetPlacedItemPrefab(ItemType type)
        {
            NetworkObject prefab = type == ItemType.Trap ? trapPrefab :
                type == ItemType.Banana ? bananaTrapPrefab : null;
            return prefab != null ? prefab.gameObject : null;
        }
        public bool TryGetPlacementGroundHit(ItemType type, Vector3 aimPoint, out RaycastHit hit)
        {
            hit = default;
            if (type != ItemType.Trap && type != ItemType.Banana)
                return false;

            Vector3 direction = aimPoint - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.001f)
                direction = transform.forward;
            direction.Normalize();

            float distance = type == ItemType.Trap ? trapPlacementDistance : bananaPlacementDistance;
            Vector3 origin = transform.position + direction * distance + Vector3.up * trapRaycastHeight;
            return Physics.Raycast(origin, Vector3.down, out hit, trapRaycastDistance,
                ~0, QueryTriggerInteraction.Ignore);
        }


        [Header("Boxing Glove")]
        [SerializeField] private float gloveRange = 2f;
        [SerializeField] private float gloveRadius = 10f;
        [SerializeField] private float gloveOriginHeight = 1f;
        [SerializeField] private LayerMask gloveHitMask = ~0;

        [Header("Thunder")]
        [SerializeField] private int thunderDamage = 40;
        [SerializeField] private float thunderStunDuration = 1.5f;
        [SerializeField] private int lightningStrikeCount = 3;
        [SerializeField] private float lightningSpreadRadius = 0.65f;
        [SerializeField] private float lightningStrikeInterval = 0.12f;

        [Header("Thunder VFX")]
        [SerializeField] private GameObject lightningVfxPrefab;
        [SerializeField] private float lightningHeightOffset = 0f;
        [SerializeField] private float lightningVfxLifetime = 2f;
        [SerializeField] private NetworkCombatAudio audio;
        private NetworkPlayerInventory inventory;
        private NetworkPlayerState playerState;
        private bool serverCallbacksRegistered;
        private NetworkObject activeBombObject;
        private NetworkBomb activeBomb;
        private Coroutine findBombCoroutine;
        private ServerMagnetSystem magnetSystem;
        private NetworkPlayerInventory.ServerItemAction bombAction;
        private NetworkPlayerInventory.ServerItemAction magnetAction;
        private bool hasBombAction;
        private bool hasMagnetAction;

        public event Action<NetworkBomb> LocalBombCookStarted;
        public event Action LocalBombCookEnded;
        public event Action BombThrowAnimationReceived;


        private void Awake()
        {
            inventory = GetComponent<NetworkPlayerInventory>();
            playerState = GetComponent<NetworkPlayerState>();
            magnetSystem = GetComponent<ServerMagnetSystem>();
        }
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (IsServer && !serverCallbacksRegistered)
            {
                if (magnetSystem != null) magnetSystem.MagnetFinished += HandleMagnetFinished;
                if (playerState != null)
                {
                    playerState.IsAlive.OnValueChanged += HandleItemEligibilityChanged;
                    playerState.IsStunned.OnValueChanged += HandleItemEligibilityChanged;
                    playerState.IsThunderShocked.OnValueChanged += HandleItemEligibilityChanged;
                    playerState.MovementPhase.OnValueChanged += HandleMovementPhaseChanged;
                }
                serverCallbacksRegistered = true;
            }
        }

        private bool ServerValidateItemUse()
        {
            return IsServer && IsSpawned && inventory != null && playerState != null
                && playerState.IsAlive.Value
                && !playerState.IsActionDisabled
                && !playerState.IsInForcedMovement;
        }

        private void HandleItemEligibilityChanged(bool previous, bool current)
        {
            if (!ServerValidateItemUse()) ServerCancelPendingItemActions();
        }

        private void HandleMovementPhaseChanged(
            ForcedMovementPhase previous, ForcedMovementPhase current)
        {
            if (!ServerValidateItemUse()) ServerCancelPendingItemActions();
        }

        private void Update()
        {
            if (!IsServer)
                return;

            if (!ServerValidateItemUse())
            {
                ServerCancelPendingItemActions();
                return;
            }

            UpdateHeldBombPosition();
        }

        [Rpc(
            SendTo.Server,
            RequireOwnership = true
        )]
        public void UseEquippedItemRpc(Vector3 aimPoint, RpcParams rpcParams = default)
        {
            if (!(GetComponent<NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            if (!ServerValidateItemUse() || !IsFiniteAimPoint(aimPoint))
                return;

            ItemType equippedItem =
                inventory.GetEquippedItem();

            switch (equippedItem)
            {
                case ItemType.IceGun:
                    ServerUseIceGun(aimPoint);
                    break;

                case ItemType.Trap:
                    ServerUseTrap(aimPoint);
                    break;
                case ItemType.Banana:
                    ServerUseBanana(aimPoint);
                    break;
                case ItemType.BoxingGlove:
                    ServerUseBoxingGlove();
                    break;
                case ItemType.Thunder:
                    ServerUseThunder();
                    break;
                case ItemType.Magnet:
                    ServerUseMagnet();
                    break;
            }
        }

        [Rpc(
            SendTo.Server,
            RequireOwnership = true
        )]
        public void StartBombCookRpc(Vector3 aimPoint, RpcParams rpcParams = default)
        {
            if (!(GetComponent<NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            if (!IsServer || !IsSpawned) return;
            if (!ServerValidateItemUse() || !IsFiniteAimPoint(aimPoint))
            {
                ServerCancelBombCook(notifyWhenIdle: true);
                return;
            }

            ServerStartBombCook(aimPoint);
        }


        private void ServerStartBombCook(Vector3 aimPoint)
        {
            if (!ServerValidateItemUse()) return;

            if (bombPrefab == null)
            {
                Debug.LogError(
                    "[BOMB] Bomb prefab not assigned."
                );
                ServerCancelBombCook(notifyWhenIdle: true);
                return;
            }

            if (!inventory.ServerHasEquippedItem(
                    ItemType.Bomb))
            {
                ServerCancelBombCook(notifyWhenIdle: true);
                return;
            }

            if (!inventory.ServerTryBeginEquippedAction(ItemType.Bomb, out NetworkPlayerInventory.ServerItemAction action))
            {
                ServerCancelBombCook(notifyWhenIdle: true);
                return;
            }

            if (activeBombObject != null)
            {
                inventory.ServerTryCancelAction(action);
                return;
            }

            Vector3 origin = transform.position + Vector3.up * bombHoldHeight;

            Vector3 direction = aimPoint - origin;

            if (direction.sqrMagnitude < 0.001f)
            {
                direction = transform.forward;
            }

            direction.Normalize();

            Vector3 spawnPosition = origin + direction * bombSpawnDistance;

            Quaternion spawnRotation = Quaternion.LookRotation(direction, Vector3.up);

            NetworkObject bombObject = null;
            try
            {
                bombObject = Instantiate(bombPrefab, spawnPosition, spawnRotation);
            NetworkBomb bomb = bombObject.GetComponent<NetworkBomb>();

            if (bomb == null)
            {
                Destroy(bombObject.gameObject);
                inventory.ServerTryCancelAction(action);
                ServerCancelBombCook(notifyWhenIdle: true);
                return;
            }

            Rigidbody rb = bombObject.GetComponent<Rigidbody>();

            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
            }
            RoomObjectVisibility.ConfigureFromCharacter(bombObject, NetworkObject);
            bombObject.Spawn();
            activeBombObject = bombObject;
            activeBomb = bomb;
            bombAction = action;
            hasBombAction = true;
            activeBomb.ServerExploded += HandleActiveBombExploded;
            bomb.ServerArm();
            BombCookStartedRpc(bombObject.NetworkObjectId);
            Debug.Log(
                $"[BOMB] Started cooking. " +
                $"Owner={OwnerClientId}"
            );
            }
            catch (Exception exception)
            {
                inventory.ServerTryCancelAction(action);
                CleanupFailedSpawn(bombObject, "Bomb", exception);
                ServerCancelBombCook(notifyWhenIdle: true);
            }
        }

        private void UpdateHeldBombPosition()
        {
            if (activeBombObject == null ||
                activeBomb == null)
            {
                return;
            }

            if (!activeBombObject.IsSpawned)
            {
                CancelBombInventoryAction();
                ClearActiveBomb();
                return;
            }

            if (activeBomb.IsExploded)
            {
                CancelBombInventoryAction();
                ClearActiveBomb();
                return;
            }

            if (activeBomb.IsThrown)
                return;

            Vector3 holdPosition =
                transform.position +
                Vector3.up * bombHoldHeight +
                transform.forward * bombSpawnDistance;

            activeBombObject.transform.position =
                holdPosition;
        }

        [Rpc(
            SendTo.Server,
            RequireOwnership = true
        )]
        public void ThrowBombRpc(Vector3 aimPoint, RpcParams rpcParams = default)
        {
            if (!(GetComponent<NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            if (!IsServer || !IsSpawned) return;
            if (!ServerValidateItemUse() || !IsFiniteAimPoint(aimPoint))
            {
                ServerCancelBombCook(notifyWhenIdle: true);
                return;
            }

            ServerThrowBomb(aimPoint);
        }


        private static bool IsFiniteAimPoint(Vector3 aimPoint)
        {
            return float.IsFinite(aimPoint.x)
                && float.IsFinite(aimPoint.y)
                && float.IsFinite(aimPoint.z);
        }

        private void ServerThrowBomb(Vector3 aimPoint)
        {
            if (!ServerValidateItemUse()) return;

            if (!hasBombAction || !inventory.ServerCanCommitAction(bombAction))
            {
                ServerCancelBombCook(notifyWhenIdle: true);
                return;
            }

            if (activeBombObject == null ||
                activeBomb == null)
            {
                return;
            }

            if (!activeBombObject.IsSpawned)
            {
                ClearActiveBomb();
                return;
            }

            if (activeBomb.IsExploded)
            {
                ClearActiveBomb();
                return;
            }

            NetworkPlayerInventory.ServerItemAction committedAction = bombAction;
            if (!inventory.ServerTryCommitAction(committedAction))
            {
                ServerCancelBombCook(notifyWhenIdle: true);
                return;
            }
            hasBombAction = false;
            bombAction = default;

            bool markedThrown;
            try
            {
                markedThrown = activeBomb.ServerMarkThrown();
            }
            catch (Exception exception)
            {
                markedThrown = activeBomb.IsThrown;
                Debug.LogError($"[BOMB] Throw publication failed | Marked={markedThrown} | {exception}");
            }
            if (!markedThrown)
            {
                bool restored = inventory.ServerTryRestoreCommittedAction(committedAction);
                Debug.LogError($"[BOMB] Throw did not start; inventory restored={restored}.");
                ServerCancelBombCook(notifyWhenIdle: true);
                return;
            }
            BombCookEndedRpc();
            Vector3 origin = activeBombObject.transform.position;

            Vector3 direction = aimPoint - origin;

            if (direction.sqrMagnitude < 0.001f)
            {
                direction = transform.forward;
            }

            direction.Normalize();

            Rigidbody rb = activeBombObject.GetComponent<Rigidbody>();

            if (rb != null)
            {
                rb.isKinematic = false;

                rb.linearVelocity = direction * bombThrowForce + Vector3.up * bombUpwardForce;
            }
            NetworkCombatAudio audio = GetComponent<NetworkCombatAudio>();
            audio?.ServerPlaySound(CombatSoundType.BombThrow, origin);

            ClearActiveBomb();
        }

        [Rpc(
            SendTo.Server,
            RequireOwnership = true
        )]
        public void CancelBombCookRpc(RpcParams rpcParams = default)
        {
            if (!(GetComponent<NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            if (!IsServer)
                return;

            ServerCancelBombCook(notifyWhenIdle: true);
        }


        private void ServerCancelBombCook(bool notifyWhenIdle = false)
        {
            if (!IsServer) return;

            if (activeBombObject == null || activeBomb == null)
            {
                CancelBombInventoryAction();
                ClearActiveBomb();
                if (notifyWhenIdle && IsSpawned) BombCookEndedRpc();
                return;
            }

            if (!activeBombObject.IsSpawned)
            {
                CancelBombInventoryAction();
                ClearActiveBomb();
                if (IsSpawned) BombCookEndedRpc();
                return;
            }

            bool cancelled = activeBomb.ServerCancel();

            if (!cancelled) return;
            CancelBombInventoryAction();
            if (IsSpawned) BombCookEndedRpc();
            Debug.Log(
                $"[BOMB] Cooking cancelled. " +
                $"Owner={OwnerClientId}"
            );
            ClearActiveBomb();
        }

        [Rpc(
    SendTo.Server,
    RequireOwnership = true
)]
        public void ToggleEquipSlotWithBombCancelRpc(int slot, RpcParams rpcParams = default)
        {
            if (!(GetComponent<NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            if (!IsServer) return;
            ServerCancelBombCook();
            inventory.ServerTryEquipSlot(slot);
        }

        private void CancelBombInventoryAction()
        {
            if (!hasBombAction) return;
            inventory.ServerTryCancelAction(bombAction);
            bombAction = default;
            hasBombAction = false;
        }

        private void ServerCancelPendingItemActions()
        {
            ServerCancelBombCook();
            if (hasMagnetAction && magnetSystem != null)
                magnetSystem.ServerCancelMagnet();
        }
        private void ClearActiveBomb()
        {
            if (activeBomb != null)
            {
                activeBomb.ServerExploded -= HandleActiveBombExploded;
            }

            activeBombObject = null;
            activeBomb = null;
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        private void BombCookStartedRpc(ulong bombNetworkObjectId)
        {
            if (findBombCoroutine != null)
                StopCoroutine(findBombCoroutine);

            findBombCoroutine = StartCoroutine(
                WaitForBombSpawn(bombNetworkObjectId)
            );
        }

        private IEnumerator WaitForBombSpawn(ulong bombNetworkObjectId)
        {
            float timeout = 2f;
            float elapsed = 0f;

            while (elapsed < timeout)
            {
                if (NetworkManager != null &&
                    NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(
                        bombNetworkObjectId,
                        out NetworkObject bombObject))
                {
                    NetworkBomb bomb =
                        bombObject.GetComponent<NetworkBomb>();

                    if (bomb != null)
                    {
                        LocalBombCookStarted?.Invoke(bomb);

                        findBombCoroutine = null;
                        yield break;
                    }
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            Debug.LogWarning(
                $"[BOMB UI] Timeout waiting for Bomb {bombNetworkObjectId}"
            );

            findBombCoroutine = null;
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        private void BombCookEndedRpc()
        {
            if (findBombCoroutine != null)
            {
                StopCoroutine(findBombCoroutine);
                findBombCoroutine = null;
            }

            LocalBombCookEnded?.Invoke();
        }
        private void ServerUseIceGun(Vector3 aimPoint)
        {
            if (!ServerValidateItemUse()) return;

            if (iceProjectilePrefab == null) return;

            if (!inventory.ServerHasEquippedItem(ItemType.IceGun)) return;
            if (!inventory.ServerTryBeginEquippedAction(ItemType.IceGun, out NetworkPlayerInventory.ServerItemAction action)) return;

            Vector3 origin = transform.position + Vector3.up * iceGunOriginHeight;

            Vector3 direction = aimPoint - origin;

            if (direction.sqrMagnitude < 0.001f)
            {
                direction = transform.forward;
            }

            direction.Normalize();

            Vector3 spawnPosition = origin + direction * iceProjectileSpawnDistance;

            Quaternion spawnRotation = Quaternion.LookRotation(direction, Vector3.up);

            NetworkObject projectile = null;
            try
            {
                projectile = Instantiate(iceProjectilePrefab, spawnPosition, spawnRotation);

            NetworkIceProjectile networkProjectile = projectile.GetComponent<NetworkIceProjectile>();

            if (networkProjectile == null)
            {
                Debug.LogError(
                    "[ICE GUN] NetworkIceProjectile component not found."
                );

                Destroy(projectile.gameObject);
                inventory.ServerTryCancelAction(action);
                return;
            }
            RoomObjectVisibility.ConfigureFromCharacter(projectile, NetworkObject);
            projectile.Spawn();

            networkProjectile.ServerInitialize(GameplayOwnerId, direction * iceProjectileSpeed);
            if (!inventory.ServerTryCommitAction(action))
            {
                inventory.ServerTryCancelAction(action);
                CleanupFailedSpawn(projectile, "IceGun", null);
                return;
            }
            }
            catch (Exception exception)
            {
                inventory.ServerTryCancelAction(action);
                CleanupFailedSpawn(projectile, "IceGun", exception);
                return;
            }
            CombatVfxNetwork.Instance?.ServerPlayGunFire(spawnPosition);
        }

        private void HandleActiveBombExploded(NetworkBomb bomb)
        {
            if (!IsServer)
                return;

            if (activeBomb != bomb)
                return;

            if (!bomb.IsThrown)
            {
                bool consumed = hasBombAction && inventory.ServerTryCommitAction(bombAction);
                if (!consumed)
                    Debug.LogError("[BOMB] Fuse exploded but its bound inventory action could not commit.");
                hasBombAction = false;
                bombAction = default;
                BombCookEndedRpc();
            }

            ClearActiveBomb();
        }

        private void ServerUseTrap(Vector3 aimPoint)
        {
            if (!ServerValidateItemUse())
                return;

            if (trapPrefab == null)
            {
                Debug.LogError(
                    "[TRAP] Trap prefab not assigned."
                );
                return;
            }

            if (!inventory.ServerHasEquippedItem(
                    ItemType.Trap))
            {
                Debug.LogWarning(
                    "[TRAP] Trap is not equipped."
                );
                return;
            }

            if (!TryGetPlacementGroundHit(ItemType.Trap, aimPoint, out RaycastHit hit))
            {
                Debug.LogWarning(
                    $"[TRAP] No ground found for aim {aimPoint}."
                );

                return;
            }

            if (!inventory.ServerTryBeginEquippedAction(ItemType.Trap, out NetworkPlayerInventory.ServerItemAction action)) return;

            NetworkObject trap = null;
            try
            {
                trap = Instantiate(
                    trapPrefab,
                    hit.point,
                    Quaternion.identity
                );

            NetworkTrap networkTrap = trap.GetComponent<NetworkTrap>();

            if (networkTrap == null)
            {
                Debug.LogError(
                    "[TRAP] NetworkTrap component not found."
                );

                Destroy(trap.gameObject);
                inventory.ServerTryCancelAction(action);
                return;
            }

            networkTrap.ServerInitialize(
                GameplayOwnerId
            );
            RoomObjectVisibility.ConfigureFromCharacter(trap, NetworkObject);
            trap.Spawn();
            if (!inventory.ServerTryCommitAction(action))
            {
                inventory.ServerTryCancelAction(action);
                CleanupFailedSpawn(trap, "Trap", null);
                return;
            }
            }
            catch (Exception exception)
            {
                inventory.ServerTryCancelAction(action);
                CleanupFailedSpawn(trap, "Trap", exception);
                return;
            }
            audio?.ServerPlaySound(CombatSoundType.TrapPlace, hit.point);
        }
        private void ServerUseBanana(Vector3 aimPoint)
        {
            if (!ServerValidateItemUse() || bananaTrapPrefab == null)
                return;

            if (!inventory.ServerHasEquippedItem(ItemType.Banana))
                return;
            if (!inventory.ServerTryBeginEquippedAction(ItemType.Banana, out NetworkPlayerInventory.ServerItemAction action)) return;

            if (!TryGetPlacementGroundHit(ItemType.Banana, aimPoint, out RaycastHit hit))
            {
                Debug.LogWarning("[BANANA] No ground found.");
                inventory.ServerTryCancelAction(action);
                return;
            }

            NetworkObject banana = null;
            try
            {
            banana = Instantiate(
                bananaTrapPrefab,
                hit.point,
                Quaternion.identity
            );

            NetworkBananaTrap bananaTrap = banana.GetComponent<NetworkBananaTrap>();

            if (bananaTrap == null)
            {
                Destroy(banana.gameObject);
                inventory.ServerTryCancelAction(action);
                return;
            }

            bananaTrap.ServerInitialize(GameplayOwnerId);
            RoomObjectVisibility.ConfigureFromCharacter(banana, NetworkObject);
            banana.Spawn();
            if (!inventory.ServerTryCommitAction(action))
            {
                inventory.ServerTryCancelAction(action);
                CleanupFailedSpawn(banana, "Banana", null);
                return;
            }
            }
            catch (Exception exception)
            {
                inventory.ServerTryCancelAction(action);
                CleanupFailedSpawn(banana, "Banana", exception);
                return;
            }
            NetworkCombatAudio audio = GetComponent<NetworkCombatAudio>();
            audio?.ServerPlaySound(CombatSoundType.BananaPlace, hit.point);
        }

        //private void ServerUseBoxingGlove()
        //{
        //    if (!ServerValidateItemUse())
        //        return;

        //    if (!inventory.ServerHasEquippedItem(ItemType.BoxingGlove))
        //        return;

        //    NetworkPlayerState attackerState =
        //        GetComponent<NetworkPlayerState>();

        //    if (attackerState == null ||
        //        !attackerState.IsAlive.Value ||
        //        attackerState.IsActionDisabled ||
        //        attackerState.IsInForcedMovement)
        //        return;

        //    Vector3 forward = transform.forward;
        //    forward.y = 0f;

        //    if (forward.sqrMagnitude < 0.001f)
        //        return;

        //    forward.Normalize();

        //    if (!inventory.ServerTryConsumeEquippedItem(ItemType.BoxingGlove))
        //        return;

        //    Vector3 origin = transform.position + Vector3.up * gloveOriginHeight;

        //    Vector3 hitCenter = origin + forward * gloveRange;
        //    NetworkPlayerCombatAnimation attackerAnimation = GetComponent<NetworkPlayerCombatAnimation>();
        //    attackerAnimation?.ServerPlayPunch();
        //    Collider[] hits = Physics.OverlapSphere(
        //        hitCenter,
        //        gloveRadius,
        //        gloveHitMask,
        //        QueryTriggerInteraction.Ignore
        //    );

        //    NetworkPlayerState closestTarget = null;
        //    float closestDistance = float.MaxValue;

        //    foreach (Collider hit in hits)
        //    {
        //        NetworkPlayerState target = hit.GetComponentInParent<NetworkPlayerState>();

        //        if (target == null ||
        //            target == attackerState ||
        //            !target.IsSpawned ||
        //            !target.IsAlive.Value)
        //            continue;

        //        Vector3 direction =
        //            target.transform.position - transform.position;

        //        direction.y = 0f;

        //        float distance = direction.magnitude;

        //        if (distance < 0.001f)
        //            continue;

        //        // Chỉ đánh Player nằm phía trước.
        //        float dot = Vector3.Dot(forward, direction.normalized);

        //        if (dot <= 0.5f)
        //            continue;

        //        if (distance < closestDistance)
        //        {
        //            closestDistance = distance;
        //            closestTarget = target;
        //        }
        //    }

        //    if (closestTarget == null)
        //    {
        //        audio?.ServerPlaySound(CombatSoundType.GloveMiss, transform.position);
        //        return;
        //    }
        //    if (closestTarget.IsShieldActive.Value)
        //    {
        //        audio?.ServerPlaySound(CombatSoundType.ShieldImpact62, closestTarget.transform.position);
        //        audio?.ServerPlaySound(CombatSoundType.GloveMissLaugh, transform.position);
        //        return;
        //    }
        //    Vector3 knockbackDirection = closestTarget.transform.position - transform.position;

        //    knockbackDirection.y = 0f;
        //    knockbackDirection.Normalize();

        //    IKnockbackReceiver receiver = null;

        //    foreach (MonoBehaviour component in
        //             closestTarget.GetComponents<MonoBehaviour>())
        //    {
        //        if (component is IKnockbackReceiver candidate)
        //        {
        //            receiver = candidate;
        //            break;
        //        }
        //    }

        //    if (receiver == null)
        //    {
        //        Debug.LogWarning("[GLOVE] Knockback receiver not found.");
        //        return;
        //    }

        //    bool applied = receiver.ServerApplyKnockback(knockbackDirection);

        //    if (applied)
        //    {
        //        NetworkPlayerCombatAnimation targetAnimation = closestTarget.GetComponent<NetworkPlayerCombatAnimation>();

        //        targetAnimation?.ServerPlayHit();
        //        GiftNetworkHandler depositHandler = FindFirstObjectByType<GiftNetworkHandler>();

        //        if (depositHandler != null)
        //        {
        //            depositHandler.ServerInterruptDeposit(
        //                closestTarget.OwnerClientId,
        //                "Glove"
        //            );
        //        }
        //        NetworkCombatAudio audio = GetComponent<NetworkCombatAudio>();
        //        Vector3 targetPosition = closestTarget.transform.position;
        //        audio?.ServerPlaySound(CombatSoundType.GlovePunch, targetPosition);
        //        audio?.ServerPlaySound(CombatSoundType.GloveHitScream, targetPosition);
        //        CombatVfxNetwork.Instance?.ServerPlayGloveHit(closestTarget.NetworkObjectId, targetPosition);
        //    }
        //}
        private void ServerUseBoxingGlove()
        {
            Debug.Log($"[GLOVE] Request | Owner={OwnerClientId}");

            if (!ServerValidateItemUse())
            {
                Debug.LogWarning("[GLOVE] Item use validation failed.");
                return;
            }

            if (!inventory.ServerHasEquippedItem(ItemType.BoxingGlove))
            {
                Debug.LogWarning("[GLOVE] Glove is not equipped.");
                return;
            }

            if (!inventory.ServerTryConsumeEquippedItem(ItemType.BoxingGlove))
            {
                Debug.LogWarning("[GLOVE] Cannot consume item.");
                return;
            }

            Vector3 origin = transform.position;
            float radius = Mathf.Max(0f, gloveRadius);
            float radiusSqr = radius * radius;

            // Animation người sử dụng Glove.
            NetworkPlayerCombatAnimation attackerAnimation =
                GetComponent<NetworkPlayerCombatAnimation>();

            attackerAnimation?.ServerPlayPunch();

            NetworkCombatAudio combatAudio =
                GetComponent<NetworkCombatAudio>();

            GiftNetworkHandler depositHandler =
                FindFirstObjectByType<GiftNetworkHandler>();

            int affectedCount = 0;
            int shieldedCount = 0;

            Debug.Log(
                $"[GLOVE AOE] Origin={origin} | Radius={radius}"
            );

            // Duyệt tất cả NetworkObject đã spawn trên Server.
            foreach (var spawnedObject in
                     NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                if (spawnedObject == null ||
                    !spawnedObject.IsSpawned)
                    continue;

                // Không đánh trúng bản thân.
                if (spawnedObject == NetworkObject)
                    continue;

                NetworkPlayerState target =
                    spawnedObject.GetComponent<NetworkPlayerState>();

                // Chỉ xử lý Player còn sống.
                if (target == null || !target.IsAlive.Value)
                    continue;

                Vector3 offset = target.transform.position - origin;

                float distance = offset.magnitude;

                Debug.Log(
                    $"[GLOVE TARGET] Client={target.OwnerClientId} | " +
                    $"Distance={distance:F2} | Radius={radius}"
                );

                // Bỏ qua Player ngoài bán kính.
                if (offset.sqrMagnitude > radiusSqr)
                    continue;

                // Tính hướng đánh văng trên mặt phẳng XZ.
                Vector3 knockbackDirection = offset;
                knockbackDirection.y = 0f;

                // Xử lý khi hai Player đứng trùng vị trí.
                if (knockbackDirection.sqrMagnitude < 0.001f)
                {
                    knockbackDirection = transform.forward;
                    knockbackDirection.y = 0f;

                    if (knockbackDirection.sqrMagnitude < 0.001f)
                        knockbackDirection = Vector3.forward;
                }

                knockbackDirection.Normalize();

                // Shield chỉ bảo vệ Player đang có Shield.
                if (target.IsShieldActive.Value)
                {
                    combatAudio?.ServerPlaySound(
                        CombatSoundType.ShieldImpact62,
                        target.transform.position
                    );

                    shieldedCount++;
                    continue;
                }

                // Tìm component xử lý Knockback.
                IKnockbackReceiver receiver = null;

                foreach (MonoBehaviour component in
                         target.GetComponents<MonoBehaviour>())
                {
                    if (component is IKnockbackReceiver candidate)
                    {
                        receiver = candidate;
                        break;
                    }
                }

                if (receiver == null)
                {
                    Debug.LogWarning(
                        $"[GLOVE] Knockback receiver not found. " +
                        $"Target={target.OwnerClientId}"
                    );

                    continue;
                }

                // Đánh văng Player ra xa người sử dụng.
                bool applied = receiver.ServerApplyKnockback(
                    knockbackDirection
                );

                Debug.Log(
                    $"[GLOVE KNOCKBACK] Target={target.OwnerClientId} | " +
                    $"Applied={applied} | Direction={knockbackDirection}"
                );

                if (!applied)
                    continue;

                // Animation Player bị đánh.
                NetworkPlayerCombatAnimation targetAnimation =
                    target.GetComponent<NetworkPlayerCombatAnimation>();

                targetAnimation?.ServerPlayHit();

                // Ngắt quá trình trả quà.
                var participant = TrollArena.Server.Room.RoomManager.Instance?.ResolveCharacter(target.NetworkObject);
                if (participant != null)
                    depositHandler?.ServerInterruptDeposit(participant.GameplayClientId, "Glove");

                Vector3 targetPosition = target.transform.position;

                // Audio.
                combatAudio?.ServerPlaySound(
                    CombatSoundType.GlovePunch,
                    targetPosition
                );

                combatAudio?.ServerPlaySound(
                    CombatSoundType.GloveHitScream,
                    targetPosition
                );

                // VFX trên từng Player bị đánh.
                CombatVfxNetwork.Instance?.ServerPlayGloveHit(
                    target.NetworkObjectId,
                    targetPosition
                );

                affectedCount++;
            }

            // Xử lý âm thanh khi không đánh văng được ai.
            if (affectedCount == 0)
            {
                combatAudio?.ServerPlaySound(
                    shieldedCount > 0
                        ? CombatSoundType.GloveMissLaugh
                        : CombatSoundType.GloveMiss,
                    origin
                );
            }

            Debug.Log(
                $"[GLOVE AOE RESULT] Owner={OwnerClientId} | " +
                $"Radius={radius} | " +
                $"Affected={affectedCount} | " +
                $"Shielded={shieldedCount}"
            );
        }
        private void ServerUseThunder()
        {
            if (!ServerValidateItemUse()) return;

            if (!inventory.ServerHasEquippedItem(ItemType.Thunder)) return;

            NetworkPlayerState attackerState = GetComponent<NetworkPlayerState>();

            if (attackerState == null ||
                !attackerState.IsAlive.Value ||
                attackerState.IsActionDisabled ||
                attackerState.IsInForcedMovement)
                return;

            if (!inventory.ServerTryConsumeEquippedItem(ItemType.Thunder)) return;

            int affectedCount = 0;
            foreach (var spawnedObject in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                if (spawnedObject == null || !spawnedObject.IsSpawned) continue;

                NetworkPlayerState targetState = spawnedObject.GetComponent<NetworkPlayerState>();

                NetworkPlayerHealth targetHealth = spawnedObject.GetComponent<NetworkPlayerHealth>();

                if (targetState == null || targetHealth == null) continue;

                if (spawnedObject == NetworkObject) continue;

                if (!targetState.IsAlive.Value || targetHealth.Health.Value <= 0) continue;

                targetHealth.ServerTakeDamage(thunderDamage);
                PlayThunderVfxRpc(targetState.transform.position);

                GiftNetworkHandler depositHandler = FindFirstObjectByType<GiftNetworkHandler>();

                if (depositHandler != null)
                {
                    var participant = TrollArena.Server.Room.RoomManager.Instance?.ResolveCharacter(targetState.NetworkObject);
                    if (participant != null)
                        depositHandler.ServerInterruptDeposit(participant.GameplayClientId, "Thunder");
                }
                float electroDelay = Mathf.Max(0, lightningStrikeCount - 1) * lightningStrikeInterval;

                if (targetHealth.Health.Value > 0 && targetState.IsAlive.Value)
                {
                    targetState.ServerApplyThunderShock(thunderStunDuration, electroDelay);
                    NetworkCombatAudio audio = GetComponent<NetworkCombatAudio>();
                    audio?.ServerPlaySound(CombatSoundType.ThunderStrike, targetState.transform.position);
                    audio?.ServerPlaySound(CombatSoundType.PlayerScream, targetState.transform.position);
                }

                affectedCount++;
            }
        }
        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayThunderVfxRpc(Vector3 targetPosition)
        {
            if (lightningVfxPrefab == null)
            {
                Debug.LogWarning("[THUNDER VFX] Prefab not assigned.");
                return;
            }
            StartCoroutine(SpawnLightningStrikes(targetPosition));
        }
        private IEnumerator SpawnLightningStrikes(Vector3 targetPosition)
        {
            int count = Mathf.Max(1, lightningStrikeCount);

            for (int i = 0; i < count; i++)
            {
                Vector2 offset = UnityEngine.Random.insideUnitCircle * lightningSpreadRadius;

                Vector3 spawnPosition =
                    targetPosition
                    + Vector3.up * lightningHeightOffset
                    + new Vector3(offset.x, 0f, offset.y);

                GameObject effect = Instantiate(
                    lightningVfxPrefab,
                    spawnPosition,
                    Quaternion.identity
                );

                foreach (ParticleSystem particle in
                         effect.GetComponentsInChildren<ParticleSystem>())
                {
                    particle.Play();
                }

                Destroy(effect, lightningVfxLifetime);

                Debug.Log($"[THUNDER VFX] Spawn lightning {i + 1}/{count}");

                if (i < count - 1)
                    yield return new WaitForSeconds(lightningStrikeInterval);
            }
        }

        private bool ServerUseMagnet()
        {
            if (!ServerValidateItemUse() || magnetSystem == null) return false;

            if (!inventory.ServerHasEquippedItem(ItemType.Magnet)) return false;

            NetworkPlayerState playerState = GetComponent<NetworkPlayerState>();

            if (playerState == null || !playerState.IsAlive.Value || playerState.IsActionDisabled || playerState.IsInForcedMovement) return false;

            if (!inventory.ServerTryBeginEquippedAction(ItemType.Magnet, out NetworkPlayerInventory.ServerItemAction action)) return false;

            magnetAction = action;
            hasMagnetAction = true;
            bool activated;
            try
            {
                activated = magnetSystem.ServerActivateMagnet();
            }
            catch (Exception exception)
            {
                Debug.LogError($"[MAGNET] Activation failed | Active={magnetSystem.MagnetActive} | {exception}");
                if (magnetSystem.MagnetActive) magnetSystem.ServerCancelMagnet();
                else CancelMagnetInventoryAction();
                return false;
            }
            if (!activated)
            {
                CancelMagnetInventoryAction();
                return false;
            }

            Debug.Log($"[MAGNET] Started | Player={OwnerClientId}");

            return true;
        }

        private void HandleMagnetFinished()
        {
            if (!IsServer || inventory == null) return;

            bool consumed = hasMagnetAction && inventory.ServerTryCommitAction(magnetAction);
            hasMagnetAction = false;
            magnetAction = default;

            Debug.Log(
                $"[MAGNET] Expired | Player={OwnerClientId} | Consumed={consumed}"
            );
        }
        private void CancelMagnetInventoryAction()
        {
            if (!hasMagnetAction) return;
            inventory.ServerTryCancelAction(magnetAction);
            hasMagnetAction = false;
            magnetAction = default;
        }
        public override void OnNetworkDespawn()
        {
            if (serverCallbacksRegistered)
            {
                if (playerState != null)
                {
                    playerState.IsAlive.OnValueChanged -= HandleItemEligibilityChanged;
                    playerState.IsStunned.OnValueChanged -= HandleItemEligibilityChanged;
                    playerState.IsThunderShocked.OnValueChanged -= HandleItemEligibilityChanged;
                    playerState.MovementPhase.OnValueChanged -= HandleMovementPhaseChanged;
                }
                if (magnetSystem != null) magnetSystem.MagnetFinished -= HandleMagnetFinished;
                serverCallbacksRegistered = false;
            }
            if (IsServer)
            {
                ServerCancelBombCook();
                if (hasMagnetAction)
                {
                    CancelMagnetInventoryAction();
                }
                ClearActiveBomb();
            }
            if (findBombCoroutine != null)
            {
                StopCoroutine(findBombCoroutine);
                findBombCoroutine = null;
            }
            if (IsClient && IsOwner) LocalBombCookEnded?.Invoke();

            base.OnNetworkDespawn();
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void RequestBombThrowAnimationRpc(RpcParams rpcParams = default)
        {
            if (!(GetComponent<NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            if (!ServerValidateItemUse())
                return;

            if (activeBomb == null ||
                activeBombObject == null ||
                !activeBombObject.IsSpawned ||
                activeBomb.IsThrown ||
                activeBomb.IsExploded)
                return;

            PlayBombThrowAnimationRpc();
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayBombThrowAnimationRpc()
        {
            BombThrowAnimationReceived?.Invoke();
        }

        private void CleanupFailedSpawn(NetworkObject spawnedObject, string itemName, Exception exception)
        {
            if (exception != null)
                Debug.LogError($"[{itemName}] Spawn transaction failed; inventory retained. {exception}");
            else
                Debug.LogError($"[{itemName}] Spawn transaction could not commit; inventory retained.");

            if (spawnedObject == null) return;
            try
            {
                if (spawnedObject.IsSpawned) spawnedObject.Despawn(true);
                else Destroy(spawnedObject.gameObject);
            }
            catch (Exception cleanupException)
            {
                Debug.LogError($"[{itemName}] Failed to clean up spawned object. {cleanupException}");
            }
        }
    }
}
