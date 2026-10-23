
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace TrollArena.Server.Gift
{
    public class DynamicGiftPositionSampler : MonoBehaviour
    {
        [Header("Sampling")]
        [SerializeField] private int candidateCount = 40;
        [SerializeField] private int maxAttempts = 200;
        [SerializeField] private float minRadius = 6f;
        [SerializeField] private float maxRadius = 20f;

        [Header("Validation")]
        [SerializeField] private LayerMask groundMask;
        [SerializeField] private LayerMask obstacleMask;
        [SerializeField] private LayerMask waterMask;
        [SerializeField] private float rayHeight = 100f;
        [SerializeField] private float navMeshTolerance = 1.5f;
        [SerializeField] private float obstacleRadius = 0.8f;
        [SerializeField] private float minGiftSeparation = 3f;
        [SerializeField] private float minPlayerDistance = 5f;
        [SerializeField] private float maxSlope = 30f;

        public List<Vector3> GenerateCandidates(
            IReadOnlyList<Vector3> playerPositions,
            IReadOnlyList<Vector3> existingGifts)
        {
            List<Vector3> result = new();

            if (playerPositions == null ||
                playerPositions.Count == 0)
                return result;

            int attempts = 0;

            while (result.Count < candidateCount &&
                   attempts < maxAttempts)
            {
                attempts++;

                Vector3 playerPosition = playerPositions[
                    Random.Range(0, playerPositions.Count)
                ];

                Vector3 raw = GenerateAnnulusPoint(
                    playerPosition
                );

                if (!TryValidatePosition(raw, out Vector3 valid))
                    continue;

                if (TooCloseToPlayers(valid, playerPositions))
                    continue;

                if (TooCloseToGifts(valid, existingGifts))
                    continue;

                if (TooCloseToGifts(valid, result))
                    continue;

                result.Add(valid);
            }

            return result;
        }

        public List<Vector3> GenerateCandidatesInRegion(
            BoxCollider region,
            IReadOnlyList<Vector3> playerPositions,
            IReadOnlyList<Vector3> existingGifts)
        {
            List<Vector3> result = new();

            if (region == null ||
                playerPositions == null ||
                playerPositions.Count == 0)
                return result;

            Bounds bounds = region.bounds;

            int attempts = 0;

            while (result.Count < candidateCount &&
                   attempts < maxAttempts)
            {
                attempts++;

                Vector3 raw = new Vector3(
                    Random.Range(bounds.min.x, bounds.max.x),
                    bounds.center.y,
                    Random.Range(bounds.min.z, bounds.max.z)
                );

                if (!TryValidatePosition(raw, out Vector3 valid))
                    continue;

                if (!IsInsideRegion(region, valid))
                    continue;

                if (TooCloseToPlayers(valid, playerPositions))
                    continue;

                if (TooCloseToGifts(valid, existingGifts))
                    continue;

                if (TooCloseToGifts(valid, result))
                    continue;

                result.Add(valid);
            }

            return result;
        }

        private static bool IsInsideRegion(
            BoxCollider region,
            Vector3 position)
        {
            Vector3 local =
                region.transform.InverseTransformPoint(position)
                - region.center;

            Vector3 half = region.size * 0.5f;

            return Mathf.Abs(local.x) <= half.x &&
                   Mathf.Abs(local.z) <= half.z;
        }

        private Vector3 GenerateAnnulusPoint(Vector3 center)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);

            float radius = Mathf.Sqrt(Random.Range(minRadius * minRadius, maxRadius * maxRadius));

            return center + new Vector3(Mathf.Cos(angle) * radius, 0f,Mathf.Sin(angle) * radius);
        }

        private bool TryValidatePosition(
            Vector3 raw,
            out Vector3 valid)
        {
            valid = default;

            if (!NavMesh.SamplePosition(
                raw,
                out NavMeshHit navHit,
                navMeshTolerance,
                NavMesh.AllAreas))
                return false;

            Vector3 origin = navHit.position + Vector3.up * rayHeight;

            int surfaceMask = groundMask.value | waterMask.value | obstacleMask.value;

            if (!Physics.Raycast(
                origin,
                Vector3.down,
                out RaycastHit hit,
                rayHeight * 2f,
                surfaceMask))
                return false;

            int hitLayer = 1 << hit.collider.gameObject.layer;

            if ((waterMask.value & hitLayer) != 0)
                return false;

            if ((groundMask.value & hitLayer) == 0)
                return false;

            if (Vector3.Angle(hit.normal, Vector3.up) > maxSlope)
                return false;
            if (Mathf.Abs(
                hit.point.y - navHit.position.y) > 0.5f)
                return false;

            valid = hit.point + Vector3.up * 0.2f;

            if (Physics.CheckSphere(
                valid + Vector3.up * 0.6f,
                obstacleRadius,
                obstacleMask))
                return false;

            return true;
        }

        private bool TooCloseToPlayers(
            Vector3 position,
            IReadOnlyList<Vector3> players)
        {
            foreach (Vector3 player in players)
            {
                if (Vector3.Distance(
                    position, player) < minPlayerDistance)
                    return true;
            }

            return false;
        }

        private bool TooCloseToGifts(
            Vector3 position,
            IReadOnlyList<Vector3> gifts)
        {
            foreach (Vector3 gift in gifts)
            {
                if (Vector3.Distance(
                    position, gift) < minGiftSeparation)
                    return true;
            }

            return false;
        }

        public float CalculatePathDistance(
            Vector3 start,
            Vector3 destination)
        {
            if (!NavMesh.SamplePosition(
                start, out NavMeshHit startHit,
                2f, NavMesh.AllAreas))
                return float.PositiveInfinity;

            if (!NavMesh.SamplePosition(
                destination, out NavMeshHit endHit,
                1f, NavMesh.AllAreas))
                return float.PositiveInfinity;

            NavMeshPath path = new();

            if (!NavMesh.CalculatePath(
                startHit.position,
                endHit.position,
                NavMesh.AllAreas,
                path))
                return float.PositiveInfinity;

            if (path.status != NavMeshPathStatus.PathComplete)
                return float.PositiveInfinity;

            float distance = 0f;

            for (int i = 1; i < path.corners.Length; i++)
            {
                distance += Vector3.Distance(
                    path.corners[i - 1],
                    path.corners[i]
                );
            }

            return distance;
        }
    }
}
