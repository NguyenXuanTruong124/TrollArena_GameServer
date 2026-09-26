using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class GiftSpawnPointProvider : MonoBehaviour
    {
        [SerializeField] private Transform[] spawnPoints;
        public  Transform[] SpawnPoints => spawnPoints;
    }
}
