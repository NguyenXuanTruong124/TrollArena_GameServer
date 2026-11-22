
using TrollArena.Server.Gift;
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

        public MapGiftSpawnPoints ActiveGiftSpawnPoints { get; private set; }
        public MapId ActiveMapId { get; private set; }

        public MapSpawnPoints ActiveSpawnPoints { get; private set; }

        public bool IsMapReady { get; private set; }

        public bool ActivateMap(MapId mapId)
        {
            mapId = ResolveCliMapOverride(mapId);

            if (IsMapReady && ActiveMapId == mapId)
            {
                return true;
            }
            GameObject targetMap;
            MapSpawnPoints targetSpawnPoints;
            MapGiftSpawnPoints targetGiftSpawns;
            switch (mapId)
            {
                case MapId.Winter:
                    targetMap = winterMap;
                    targetSpawnPoints = winterSpawnPoints;
                    targetGiftSpawns = winterGiftSpawnPoints;
                    break;

                case MapId.Arena:
                    targetMap = arenaMap;
                    targetSpawnPoints = arenaSpawnPoints;
                    targetGiftSpawns = arenaGiftSpawnPoints;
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
            IsMapReady = true;
            Debug.Log($"[SERVER MAP] Activated {mapId}");
            return true;
        }

        private static MapId ResolveCliMapOverride(MapId requested)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg.Equals("-map=winter", System.StringComparison.OrdinalIgnoreCase) ||
                    (arg.Equals("-map", System.StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && args[i + 1].Equals("winter", System.StringComparison.OrdinalIgnoreCase)))
                {
                    return MapId.Winter;
                }
                if (arg.Equals("-map=fire", System.StringComparison.OrdinalIgnoreCase) ||
                    arg.Equals("-map=arena", System.StringComparison.OrdinalIgnoreCase) ||
                    (arg.Equals("-map", System.StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length &&
                     (args[i + 1].Equals("fire", System.StringComparison.OrdinalIgnoreCase) || args[i + 1].Equals("arena", System.StringComparison.OrdinalIgnoreCase))))
                {
                    return MapId.Arena;
                }
            }
            return requested;
        }
    }
}
