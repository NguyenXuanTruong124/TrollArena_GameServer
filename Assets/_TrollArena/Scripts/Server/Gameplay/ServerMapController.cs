
using TrollArena.Server.Gift;
using TrollArena.Server.Spawn;
using TrollArena.Shared.Room;
using UnityEngine;

namespace TrollArena.Server.Gameplay
{
    public class ServerMapController : MonoBehaviour
    {
        [Header("Map Instances")]
        [SerializeField] private GameObject winterMap;
        [SerializeField] private GameObject arenaMap;

        [Header("Spawn Points")]
        [SerializeField] private MapSpawnPoints winterSpawnPoints;
        [SerializeField] private MapSpawnPoints arenaSpawnPoints;
        [Header("Gift Spawn Points")]
        [SerializeField] private MapGiftSpawnPoints winterGiftSpawnPoints;
        [SerializeField] private MapGiftSpawnPoints arenaGiftSpawnPoints;
        [SerializeField] private MapSpawnRegions winterSpawnRegions;
        [SerializeField] private MapSpawnRegions arenaSpawnRegions;

        public MapSpawnRegions ActiveSpawnRegions { get; private set; }
        public MapGiftSpawnPoints ActiveGiftSpawnPoints { get; private set; }
        public MapId ActiveMapId { get; private set; }

        public MapSpawnPoints ActiveSpawnPoints { get; private set; }

        public bool IsMapReady { get; private set; }

        public bool ActivateMap(MapId mapId)
        {
            if (IsMapReady && ActiveMapId == mapId)
            {
                return true;
            }
            GameObject targetMap;
            MapSpawnPoints targetSpawnPoints;
            MapGiftSpawnPoints targetGiftSpawns;
            MapSpawnRegions targetSpawnRegions;
            switch (mapId)
            {
                case MapId.Winter:
                    targetMap = winterMap;
                    targetSpawnPoints = winterSpawnPoints;
                    targetGiftSpawns = winterGiftSpawnPoints;
                    targetSpawnRegions = winterSpawnRegions;
                    break;

                case MapId.Arena:
                    targetMap = arenaMap;
                    targetSpawnPoints = arenaSpawnPoints;
                    targetGiftSpawns = arenaGiftSpawnPoints;
                    targetSpawnRegions = arenaSpawnRegions;
                    break;

                default:
                    Debug.LogError(
                        $"[SERVER MAP] Invalid MapId={mapId}"
                    );
                    return false;
            }

            if (winterMap == null || arenaMap == null ||
                targetMap == null ||
                targetSpawnPoints == null ||
                targetGiftSpawns == null)
            {
                Debug.LogError(
                    $"[SERVER MAP] Missing configuration for {mapId}"
                );
                return false;
            }
            winterMap.SetActive(mapId == MapId.Winter);
            arenaMap.SetActive(mapId == MapId.Arena);
            Physics.SyncTransforms();

            ActiveMapId = mapId;
            ActiveSpawnPoints = targetSpawnPoints;
            ActiveGiftSpawnPoints = targetGiftSpawns;
            if (targetSpawnRegions == null)
            {
                targetSpawnRegions = targetMap.GetComponentInChildren<MapSpawnRegions>(true);
            }

            ActiveSpawnRegions = targetSpawnRegions;
            IsMapReady = true;
            if (ActiveSpawnRegions == null)
            {
                Debug.LogWarning(
                    $"[SERVER MAP] Missing Spawn Regions for {mapId}"
                );
            }
            else
            {
                Debug.Log(
                    $"[MAP REGION] Map={mapId} | " +
                    $"Provider={ActiveSpawnRegions.name} | " +
                    $"Count={ActiveSpawnRegions.Regions?.Count ?? 0}"
                );
            }

            Debug.Log($"[SERVER MAP] Activated {mapId}");
            return true;
        }
    }
}
