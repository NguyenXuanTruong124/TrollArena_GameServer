using System.Collections;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Combat
{
    public class ServerBomb : NetworkBehaviour
    {
        [SerializeField]
        private float fuseTime = 2f;

        [SerializeField]
        private float explosionRadius = 5f;

        private bool exploded;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (!IsServer)
                return;

            StartCoroutine(FuseRoutine());
        }

        private IEnumerator FuseRoutine()
        {
            yield return new WaitForSeconds(
                fuseTime
            );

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

            Debug.Log(
                $"[BOMB] Explosion at " +
                $"{transform.position}, " +
                $"Hits={hits.Length}"
            );

            // Damage / knockback thêm bước kế.
            NetworkObject.Despawn(true);
        }
    }
}