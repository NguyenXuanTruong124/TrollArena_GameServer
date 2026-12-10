using System;
using System.Collections;
using System.Collections.Generic;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Combat
{
    [RequireComponent(typeof(NetworkObject))]
    public class NetworkBomb : NetworkBehaviour
    {
        [Header("Fuse")]
        [SerializeField] private float fuseTime = 2f;

        [Header("Explosion")]
        [SerializeField] private float explosionRadius = 5f;
        [SerializeField] private int explosionDamage = 30;

        [Header("Presentation")]
        [SerializeField] private Renderer[] visualRenderers;

        [Header("Camera Shake")]
        [SerializeField] private float maxShakeIntensity = 2.5f;
        [SerializeField] private float minShakeIntensity = 0.4f;
        [SerializeField] private float shakeDuration = 0.4f;

        private bool armed;
        private bool thrown;
        private bool exploded;

        private Coroutine fuseCoroutine;
        private readonly NetworkVariable<double> explodeServerTime =
    new(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );
        public double ExplodeServerTime =>
    explodeServerTime.Value;

        public float RemainingFuseTime
        {
            get
            {
                if (!IsSpawned ||
                    NetworkManager == null ||
                    explodeServerTime.Value <= 0)
                {
                    return 0f;
                }

                double remaining =
                    explodeServerTime.Value -
                    NetworkManager.ServerTime.Time;

                return Mathf.Max(
                    0f,
                    (float)remaining
                );
            }
        }

        public bool IsArmed => armed;
        public bool IsThrown => thrown;
        public bool IsExploded => exploded;

        // Server-side callback.
        public event Action<NetworkBomb> ServerExploded;


        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            // Gameplay bomb đang được cook:
            // model equip trên tay sẽ đảm nhiệm phần visual.
            SetVisual(false);

            if (!IsServer)
                return;

            armed = false;
            thrown = false;
            exploded = false;
            fuseCoroutine = null;
        }


        // =========================================================
        // ARM
        // =========================================================

        public void ServerArm()
        {
            if (!IsServer)
                return;

            if (armed || exploded)
                return;

            armed = true;
            explodeServerTime.Value = NetworkManager.ServerTime.Time + fuseTime;
            fuseCoroutine = StartCoroutine(FuseRoutine());

            Debug.Log(
                $"[BOMB] Armed. FuseTime={fuseTime}"
            );
        }


        // =========================================================
        // THROW
        // =========================================================

        public bool ServerMarkThrown()
        {
            if (!IsServer)
                return false;

            if (!armed || thrown || exploded)
                return false;

            thrown = true;

            // Từ thời điểm throw, NetworkBomb trở thành
            // visual chính của quả bomb.
            SetVisualRpc(true);

            Debug.Log("[BOMB] Thrown.");

            return true;
        }


        // =========================================================
        // CANCEL
        // =========================================================

        public bool ServerCancel()
        {
            if (!IsServer)
                return false;

            if (!armed || thrown || exploded)
                return false;

            if (fuseCoroutine != null)
            {
                StopCoroutine(fuseCoroutine);
                fuseCoroutine = null;
            }

            armed = false;

            Debug.Log("[BOMB] Cooking cancelled.");
            explodeServerTime.Value = 0;
            if (NetworkObject != null &&
                NetworkObject.IsSpawned)
            {
                NetworkObject.Despawn(true);
            }

            return true;
        }


        // =========================================================
        // FUSE
        // =========================================================

        private IEnumerator FuseRoutine()
        {
            Debug.Log(
                $"[BOMB] Fuse started. FuseTime={fuseTime}"
            );

            yield return new WaitForSeconds(fuseTime);

            Debug.Log("[BOMB] Fuse finished -> Explode");

            fuseCoroutine = null;

            Explode();
        }


        // =========================================================
        // EXPLOSION
        // =========================================================

        private void Explode()
        {
            if (!IsServer || exploded)
                return;

            exploded = true;

            Vector3 explosionPosition = transform.position;

            Collider[] hits = Physics.OverlapSphere(
                explosionPosition,
                explosionRadius
            );

            HashSet<NetworkPlayerHealth> damagedPlayers = new();

            foreach (Collider hit in hits)
            {
                NetworkPlayerHealth health =
                    hit.GetComponentInParent<NetworkPlayerHealth>();

                if (health == null)
                    continue;

                // Tránh damage nhiều lần nếu player có nhiều collider.
                if (!damagedPlayers.Add(health))
                    continue;

                health.ServerTakeDamage(explosionDamage);

                // Tính khoảng cách từ player đến tâm nổ.
                float distance = Vector3.Distance(
                    explosionPosition,
                    health.transform.position
                );

                // 0 = sát tâm nổ, 1 = ở rìa bán kính nổ.
                float normalizedDistance =
                    explosionRadius > 0f
                        ? Mathf.Clamp01(distance / explosionRadius)
                        : 1f;

                // Gần bomb rung mạnh, xa bomb rung nhẹ.
                float intensity = Mathf.Lerp(
                    maxShakeIntensity,
                    minShakeIntensity,
                    normalizedDistance
                );

                BombCameraShakeReceiver shakeReceiver =
                    health.GetComponent<BombCameraShakeReceiver>();

                if (shakeReceiver == null)
                {
                    Debug.LogWarning(
                        $"[BOMB] Shake receiver missing | " +
                        $"ClientId={health.OwnerClientId}"
                    );

                    continue;
                }

                var participant = TrollArena.Server.Room.RoomManager.Instance?.ResolveCharacter(health.NetworkObject);
                if (participant == null || !participant.IsConnected || NetworkManager == null ||
                    !NetworkManager.ConnectedClients.ContainsKey(participant.ClientId) ||
                    health.OwnerClientId != participant.ClientId) continue;
                shakeReceiver.TriggerCameraShakeRpc(
                    intensity,
                    shakeDuration,
                    RpcTarget.Single(
                        participant.ClientId,
                        RpcTargetUse.Temp
                    )
                );

                Debug.Log(
                    $"[BOMB SHAKE] Sent | " +
                    $"ClientId={health.OwnerClientId} | " +
                    $"Distance={distance:F2} | " +
                    $"Intensity={intensity:F2}"
                );
            }

            Debug.Log(
                $"[BOMB] Explosion | " +
                $"Position={explosionPosition} | " +
                $"PlayersHit={damagedPlayers.Count}"
            );
            if (CombatVfxNetwork.Instance != null)
            {
                CombatVfxNetwork.Instance.ServerPlayBombExplosion(
                    explosionPosition
                );
            }
            else
            {
                Debug.LogWarning(
                    "[BOMB VFX] CombatVfxNetwork is not spawned."
                );
            }
            ServerExploded?.Invoke(this);

            if (NetworkObject != null && NetworkObject.IsSpawned)
            {
                NetworkObject.Despawn(true);
            }
        }


        // =========================================================
        // VISUAL
        // =========================================================

        private void SetVisual(bool visible)
        {
            if (visualRenderers == null)
                return;

            foreach (Renderer renderer in visualRenderers)
            {
                if (renderer != null)
                    renderer.enabled = visible;
            }
        }


        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void SetVisualRpc(bool visible)
        {
            SetVisual(visible);
        }
    }
}