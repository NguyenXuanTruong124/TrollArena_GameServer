using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class SantaBase : MonoBehaviour
    {
        private int baseId;
        public int BaseId => baseId;
        [SerializeField] private BoxCollider depositZone;

        public bool IsInside(Vector3 position)
        {
            if (depositZone == null)
            {
                Debug.LogError($"[SANTA BASE] DepositZone is NULL | BaseId={baseId}");
                return false;
            }

            Bounds bounds = depositZone.bounds;

            Debug.Log(
                $"[SANTA BASE CHECK] " +
                $"BaseId={baseId} | " +
                $"PlayerPos={position} | " +
                $"BoundsCenter={bounds.center} | " +
                $"BoundsMin={bounds.min} | " +
                $"BoundsMax={bounds.max} | " +
                $"TransformPos={depositZone.transform.position}"
            );

            bool inside = bounds.Contains(position);

            Debug.Log(
                $"[SANTA BASE CHECK] BaseId={baseId} | Inside={inside}"
            );

            return inside;
        }
    }
}
