using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Item
{
    public class ServerItemSpawnSystem : MonoBehaviour
    {
        [SerializeField]
        private List<ItemSpawnPoint> spawnPoints = new();

        [SerializeField]
        private List<NetworkObject> itemPrefabs = new();

        [SerializeField]
        private int initialSpawnCount = 5;
        public void Initialize()
        {
            SpawnInitialItems();
        }

        private void SpawnInitialItems()
        {
            if (spawnPoints.Count == 0)
            {
                Debug.LogWarning(
                    "[ITEM SPAWN] No spawn points configured."
                );
                return;
            }

            if (itemPrefabs.Count == 0)
            {
                Debug.LogWarning(
                    "[ITEM SPAWN] No item prefabs configured."
                );
                return;
            }

            int spawnCount =
                Mathf.Min(
                    initialSpawnCount,
                    spawnPoints.Count
                );

            List<ItemSpawnPoint> availablePoints =
                new(spawnPoints);

            for (int i = 0; i < spawnCount; i++)
            {
                int pointIndex =
                    Random.Range(
                        0,
                        availablePoints.Count
                    );

                ItemSpawnPoint point =
                    availablePoints[pointIndex];

                availablePoints.RemoveAt(pointIndex);

                NetworkObject prefab =
                    itemPrefabs[
                        Random.Range(
                            0,
                            itemPrefabs.Count
                        )
                    ];

                SpawnItem(prefab, point);
            }
        }

        private void SpawnItem(
            NetworkObject prefab,
            ItemSpawnPoint point)
        {
            NetworkObject instance =
                Instantiate(
                    prefab,
                    point.Position,
                    point.Rotation
                );

            instance.Spawn();

            Debug.Log(
                $"[ITEM SPAWN] Spawned " +
                $"{prefab.name} at {point.Position}"
            );
        }
    }
}