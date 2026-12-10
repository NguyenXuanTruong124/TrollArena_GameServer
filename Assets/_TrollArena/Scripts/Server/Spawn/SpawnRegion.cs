
using UnityEngine;

namespace TrollArena.Server.Spawn
{
    [DisallowMultipleComponent]
    public class SpawnRegion : MonoBehaviour
    {
        [Header("Region Identity")]
        [SerializeField] private int regionId;
        [SerializeField] private string regionName;

        [Header("Region Bounds")]
        [SerializeField] private BoxCollider[] regionBounds;

        [Header("Allowed Resources")]
        [SerializeField] private bool allowGift = true;
        [SerializeField] private bool allowItem = true;
        [SerializeField] private bool allowBuff = true;

        public int RegionId => regionId;
        public string RegionName => regionName;

        public bool AllowGift => allowGift;
        public bool AllowItem => allowItem;
        public bool AllowBuff => allowBuff;

        private void Reset()
        {
            CollectRegionBounds();
        }

        private void Awake()
        {
            if (regionBounds == null ||
                regionBounds.Length == 0)
            {
                CollectRegionBounds();
            }
        }

        [ContextMenu("Collect Region Bounds")]
        private void CollectRegionBounds()
        {
            regionBounds =
                GetComponentsInChildren<BoxCollider>(true);
        }

        public bool ContainsPosition(Vector3 worldPosition)
        {
            if (regionBounds == null)
                return false;

            foreach (BoxCollider bounds in regionBounds)
            {
                if (bounds == null ||
                    !bounds.enabled ||
                    !bounds.gameObject.activeInHierarchy)
                    continue;

                Vector3 localPosition =
                    bounds.transform.InverseTransformPoint(
                        worldPosition
                    ) - bounds.center;

                Vector3 halfSize = bounds.size * 0.5f;

                if (Mathf.Abs(localPosition.x) <= halfSize.x &&
                    Mathf.Abs(localPosition.y) <= halfSize.y &&
                    Mathf.Abs(localPosition.z) <= halfSize.z)
                {
                    return true;
                }
            }

            return false;
        }

        public bool TryGetRandomPosition(out Vector3 position)
        {
            position = default;

            if (regionBounds == null ||
                regionBounds.Length == 0)
                return false;

            float totalArea = 0f;

            foreach (BoxCollider bounds in regionBounds)
            {
                totalArea += GetBoundsArea(bounds);
            }

            if (totalArea <= 0f)
                return false;

            float roll = Random.value * totalArea;

            BoxCollider selected = null;

            foreach (BoxCollider bounds in regionBounds)
            {
                float area = GetBoundsArea(bounds);

                if (area <= 0f)
                    continue;

                selected = bounds;
                roll -= area;

                if (roll <= 0f)
                    break;
            }

            if (selected == null)
                return false;

            Vector3 halfSize = selected.size * 0.5f;

            Vector3 localPosition = selected.center +
                new Vector3(
                    Random.Range(-halfSize.x, halfSize.x),
                    0f,
                    Random.Range(-halfSize.z, halfSize.z)
                );

            position = selected.transform.TransformPoint(
                localPosition
            );

            return true;
        }

        private float GetBoundsArea(BoxCollider bounds)
        {
            if (bounds == null ||
                !bounds.enabled ||
                !bounds.gameObject.activeInHierarchy)
                return 0f;

            Vector3 scale = bounds.transform.lossyScale;

            return Mathf.Abs(
                bounds.size.x * scale.x *
                bounds.size.z * scale.z
            );
        }

        private void OnDrawGizmos()
        {
            BoxCollider[] boundsList = regionBounds;

            if (boundsList == null ||
                boundsList.Length == 0)
            {
                boundsList =
                    GetComponentsInChildren<BoxCollider>(true);
            }

            Matrix4x4 previousMatrix = Gizmos.matrix;

            foreach (BoxCollider bounds in boundsList)
            {
                if (bounds == null)
                    continue;

                Gizmos.matrix =
                    bounds.transform.localToWorldMatrix;

                Gizmos.color =
                    new Color(0f, 1f, 0.4f, 0.08f);

                Gizmos.DrawCube(
                    bounds.center,
                    bounds.size
                );

                Gizmos.color =
                    new Color(0f, 1f, 0.4f, 0.9f);

                Gizmos.DrawWireCube(
                    bounds.center,
                    bounds.size
                );
            }

            Gizmos.matrix = previousMatrix;
        }
    }
}
