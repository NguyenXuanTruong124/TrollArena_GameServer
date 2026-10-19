using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Spawn
{
    public class SpawnPositionRegistry : MonoBehaviour
    {
        [SerializeField]
        private float minSeparation = 5f;

        private readonly List<NetworkObject> trackedObjects = new();

        public void Register(NetworkObject obj)
        {
            if (obj == null || trackedObjects.Contains(obj))
                return;

            trackedObjects.Add(obj);
        }

        public void Unregister(NetworkObject obj)
        {
            trackedObjects.Remove(obj);
        }

        public bool IsPositionAvailable(Vector3 position)
        {
            Cleanup();

            foreach (NetworkObject obj in trackedObjects)
            {
                Vector3 other = obj.transform.position;

                // So sánh trên mặt phẳng XZ
                float distance = Vector2.Distance(
                    new Vector2(position.x, position.z),
                    new Vector2(other.x, other.z)
                );

                if (distance < minSeparation)
                    return false;
            }

            return true;
        }

        public List<Vector3> FilterAvailablePositions(
            IReadOnlyList<Vector3> candidates)
        {
            List<Vector3> result = new();

            if (candidates == null)
                return result;

            foreach (Vector3 candidate in candidates)
            {
                if (IsPositionAvailable(candidate))
                    result.Add(candidate);
            }

            return result;
        }

        private void Cleanup()
        {
            trackedObjects.RemoveAll(
                obj => obj == null || !obj.IsSpawned
            );
        }

        public void Clear()
        {
            trackedObjects.Clear();
        }
    }
}