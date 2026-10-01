using UnityEngine;

namespace TrollArena.Server.Item
{
    public class ItemSpawnPoint : MonoBehaviour
    {
        [SerializeField]
        private Transform spawnTransform;

        public Vector3 Position =>
            spawnTransform != null
                ? spawnTransform.position
                : transform.position;

        public Quaternion Rotation =>
            spawnTransform != null
                ? spawnTransform.rotation
                : transform.rotation;
    }
}