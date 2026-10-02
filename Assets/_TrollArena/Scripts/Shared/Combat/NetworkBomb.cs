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
        [SerializeField] private float fuseTime = 2f;
        [SerializeField] private float explosionRadius = 5f;
        [SerializeField] private int explosionDamage = 30;
        private bool exploded;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (!IsServer)
                return;

            exploded = false;

            StartCoroutine(FuseRoutine());
        }

        private IEnumerator FuseRoutine()
        {
            yield return new WaitForSeconds(fuseTime);

            Explode();
        }
        private void Explode()
        {
            if (!IsServer || exploded)
                return;

            exploded = true;

            Collider[] hits =
                Physics.OverlapSphere(
                    transform.position,
                    explosionRadius
                );

            HashSet<NetworkPlayerHealth> damagedPlayers = new();

            foreach (Collider hit in hits)
            {
                NetworkPlayerHealth health =
                    hit.GetComponentInParent<NetworkPlayerHealth>();

                if (health == null)
                    continue;

                // Player có nhiều collider thì không damage nhiều lần.
                if (!damagedPlayers.Add(health))
                    continue;

                health.ServerTakeDamage(explosionDamage);
            }

            Debug.Log(
                $"[BOMB] Explosion. " +
                $"Position={transform.position}, " +
                $"PlayersHit={damagedPlayers.Count}"
            );

            if (NetworkObject != null && NetworkObject.IsSpawned)
            {
                NetworkObject.Despawn(true);
            }
        }
    }
}