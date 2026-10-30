using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Spawn
{
    public class SpawnPositionRegistry : MonoBehaviour
    {
        [SerializeField]
        private float minSeparation = 5f;

        //private readonly List<NetworkObject> trackedObjects = new();
        private readonly Dictionary<string, List<NetworkObject>> roomTrackedObjects = new();
        public void Register(string roomId, NetworkObject obj)
        {
            if (string.IsNullOrEmpty(roomId) || obj == null)
                return;

            if (!roomTrackedObjects.TryGetValue(roomId, out var objects))
            {
                objects = new List<NetworkObject>();
                roomTrackedObjects.Add(roomId, objects);
            }

            if (!objects.Contains(obj))
                objects.Add(obj);
        }

        public void Unregister(string roomId, NetworkObject obj)
        {
            if (string.IsNullOrEmpty(roomId))
                return;

            if (!roomTrackedObjects.TryGetValue(roomId, out var objects))
                return;

            objects.Remove(obj);

            if (objects.Count == 0)
                roomTrackedObjects.Remove(roomId);
        }

        public bool IsPositionAvailable(string roomId, Vector3 position)
        {
            if (string.IsNullOrEmpty(roomId))
                return false;

            Cleanup(roomId);

            if (!roomTrackedObjects.TryGetValue(roomId, out var objects))
                return true;

            foreach (NetworkObject obj in objects)
            {
                Vector3 other = obj.transform.position;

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
    string roomId,
    IReadOnlyList<Vector3> candidates)
        {
            List<Vector3> result = new();

            if (candidates == null)
                return result;

            foreach (Vector3 candidate in candidates)
            {
                if (IsPositionAvailable(roomId, candidate))
                    result.Add(candidate);
            }

            return result;
        }

        private void Cleanup(string roomId)
        {
            if (!roomTrackedObjects.TryGetValue(roomId, out var objects))
                return;

            objects.RemoveAll(obj => obj == null || !obj.IsSpawned);

            if (objects.Count == 0)
                roomTrackedObjects.Remove(roomId);
        }

        public void ClearRoom(string roomId)
        {
            roomTrackedObjects.Remove(roomId);
        }

        public void Clear()
        {
            roomTrackedObjects.Clear();
        }
    }
}