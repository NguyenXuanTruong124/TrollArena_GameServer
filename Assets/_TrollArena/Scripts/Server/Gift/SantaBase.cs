using TrollArena.Shared.Room;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class SantaBase : MonoBehaviour
    {
        private int baseId;
        public int BaseId => baseId;
        [SerializeField] private MapId mapId = MapId.Winter;
        public MapId MapId => mapId;
        [SerializeField] private BoxCollider depositZone;
        [SerializeField] private float depositTolerance = 0.75f;

        public bool IsInside(Vector3 position)
        {
            if (depositZone == null)
            {
                Debug.LogError($"[SANTA BASE] DepositZone is NULL | BaseId={baseId}");
                return false;
            }
            Vector3 closestPoint =
        depositZone.ClosestPoint(position);
            float distance =
        Vector3.Distance(position, closestPoint);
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
            bounds.Expand(new Vector3(
        depositTolerance * 2f,
        0f,
        depositTolerance * 2f
    ));
            //bool inside = bounds.Contains(position);
            bool inside = distance <= 0.8f;
            Debug.Log(
                $"[SANTA BASE CHECK] BaseId={baseId} | Inside={inside}"
            );

            return inside;
        }
    }
}
