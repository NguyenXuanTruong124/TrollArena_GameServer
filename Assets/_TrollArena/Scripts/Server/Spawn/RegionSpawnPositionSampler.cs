
using System.Collections.Generic;
using UnityEngine;

namespace TrollArena.Server.Spawn
{
    [DisallowMultipleComponent]
    public class RegionSpawnPositionSampler : MonoBehaviour
    {
        [Header("Sampling")]
        [SerializeField] private int maxAttempts = 200;
        [SerializeField] private float minRadius = 6f;
        [SerializeField] private float maxRadius = 20f;

        [Header("Surface Layers")]
        [SerializeField] private LayerMask groundMask;
        [SerializeField] private LayerMask waterMask;
        [SerializeField] private LayerMask obstacleMask;

        [Header("Surface Validation")]
        [SerializeField] private float rayHeight = 100f;
        [SerializeField] private float maxSlope = 30f;
        [SerializeField] private float edgeCheckRadius = 0.4f;
        [SerializeField] private float maxHeightDifference = 0.5f;

        [Header("Clearance")]
        [SerializeField] private float obstacleRadius = 0.8f;
        [SerializeField] private float obstacleCheckHeight = 1f;
        [SerializeField] private float minPlayerDistance = 5f;

        [Header("Dependencies")]
        [SerializeField] private SpawnPositionRegistry spawnRegistry;

        [Header("Debug")]
        [SerializeField] private bool debugLog = true;

        private readonly List<Vector3> regionPlayers = new();

        public bool TrySamplePosition(
            string roomId,
            SpawnRegion region,
            IReadOnlyList<Vector3> playerPositions,
            out Vector3 position)
        {
            position = default;

            if (string.IsNullOrEmpty(roomId) ||
                region == null ||
                playerPositions == null ||
                spawnRegistry == null ||
                groundMask.value == 0)
            {
                return false;
            }

            regionPlayers.Clear();

            foreach (Vector3 playerPosition in playerPositions)
            {
                if (region.ContainsPosition(playerPosition))
                {
                    regionPlayers.Add(playerPosition);
                }
            }

            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                Vector3 rawPosition;

                if (regionPlayers.Count > 0)
                {
                    Vector3 center = regionPlayers[
                        Random.Range(0, regionPlayers.Count)
                    ];

                    rawPosition = GenerateAnnulusPoint(center);
                }
                else
                {
                    if (!region.TryGetRandomPosition(
                        out rawPosition))
                    {
                        return false;
                    }
                }

                if (!TryValidateSurface(
                    rawPosition,
                    out Vector3 validPosition))
                {
                    continue;
                }

                if (!region.ContainsPosition(validPosition))
                    continue;

                if (TooCloseToPlayers(
                    validPosition,
                    playerPositions))
                {
                    continue;
                }

                if (!spawnRegistry.IsPositionAvailable(
                    roomId,
                    validPosition))
                {
                    continue;
                }

                position = validPosition;

                if (debugLog)
                {
                    Debug.Log(
                        $"[REGION SAMPLER] SUCCESS | " +
                        $"Room={roomId} | " +
                        $"Region={region.RegionName} | " +
                        $"Players={regionPlayers.Count} | " +
                        $"Position={position} | " +
                        $"Attempts={attempt + 1}"
                    );
                }

                return true;
            }

            if (debugLog)
            {
                Debug.LogWarning(
                    $"[REGION SAMPLER] FAILED | " +
                    $"Room={roomId} | " +
                    $"Region={region.RegionName} | " +
                    $"Players={regionPlayers.Count} | " +
                    $"Attempts={maxAttempts}"
                );
            }

            return false;
        }

        private Vector3 GenerateAnnulusPoint(Vector3 center)
        {
            float angle = Random.Range(
                0f,
                Mathf.PI * 2f
            );

            float radius = Mathf.Sqrt(
                Random.Range(
                    minRadius * minRadius,
                    maxRadius * maxRadius
                )
            );

            return center + new Vector3(
                Mathf.Cos(angle) * radius,
                0f,
                Mathf.Sin(angle) * radius
            );
        }

        private bool TryValidateSurface(
            Vector3 rawPosition,
            out Vector3 validPosition)
        {
            validPosition = default;

            if (!TryGetGround(rawPosition, out RaycastHit hit))
                return false;

            Vector3 groundPosition = hit.point;

            if (!HasSafeGroundAround(groundPosition))
                return false;

            Vector3 obstacleCheckPosition =
                groundPosition +
                Vector3.up * obstacleCheckHeight;

            if (Physics.CheckSphere(
                obstacleCheckPosition,
                obstacleRadius,
                obstacleMask,
                QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            validPosition = groundPosition;

            return true;
        }

        private bool TryGetGround(
            Vector3 position,
            out RaycastHit hit)
        {
            Vector3 origin =
                position + Vector3.up * rayHeight;

            int solidMask =
                groundMask.value |
                obstacleMask.value;

            float rayDistance = rayHeight * 2f;

            if (!Physics.Raycast(
                origin,
                Vector3.down,
                out hit,
                rayDistance,
                solidMask,
                QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            int hitLayer =
                1 << hit.collider.gameObject.layer;

            if ((obstacleMask.value & hitLayer) != 0)
                return false;

            if ((groundMask.value & hitLayer) == 0)
                return false;

            if (Vector3.Angle(
                hit.normal,
                Vector3.up) > maxSlope)
            {
                return false;
            }

            // Water trigger phải được kiểm tra riêng.
            if (Physics.Raycast(
                origin,
                Vector3.down,
                out RaycastHit waterHit,
                rayDistance,
                waterMask,
                QueryTriggerInteraction.Collide))
            {
                if (waterHit.point.y >= hit.point.y)
                    return false;
            }

            return true;
        }

        private bool HasSafeGroundAround(Vector3 center)
        {
            return CheckSupport(
                       center,
                       Vector3.forward * edgeCheckRadius)
                && CheckSupport(
                       center,
                       Vector3.back * edgeCheckRadius)
                && CheckSupport(
                       center,
                       Vector3.left * edgeCheckRadius)
                && CheckSupport(
                       center,
                       Vector3.right * edgeCheckRadius);
        }

        private bool CheckSupport(
            Vector3 center,
            Vector3 offset)
        {
            if (!TryGetGround(
                center + offset,
                out RaycastHit hit))
            {
                return false;
            }

            return Mathf.Abs(
                hit.point.y - center.y
            ) <= maxHeightDifference;
        }

        private bool TooCloseToPlayers(
            Vector3 position,
            IReadOnlyList<Vector3> playerPositions)
        {
            float minDistanceSqr =
                minPlayerDistance * minPlayerDistance;

            foreach (Vector3 playerPosition in playerPositions)
            {
                Vector3 delta = position - playerPosition;
                delta.y = 0f;

                if (delta.sqrMagnitude < minDistanceSqr)
                    return true;
            }

            return false;
        }
    }
}
