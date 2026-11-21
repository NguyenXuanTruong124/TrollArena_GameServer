
using TrollArena.Shared.Room;
using UnityEngine;

namespace TrollArena.Server.Gameplay
{
    public class MapSpawnPoints : MonoBehaviour
    {
        [SerializeField] private MapId mapId;

        [Header("FFA")]
        [SerializeField] private Transform[] ffaSpawnPoints;

        [Header("2 VS 2")]
        [SerializeField] private Transform[] teamASpawnPoints;
        [SerializeField] private Transform[] teamBSpawnPoints;

        public MapId MapId => mapId;

        public Transform[] FfaSpawnPoints => ffaSpawnPoints;
        public Transform[] TeamASpawnPoints => teamASpawnPoints;
        public Transform[] TeamBSpawnPoints => teamBSpawnPoints;
    }
}
