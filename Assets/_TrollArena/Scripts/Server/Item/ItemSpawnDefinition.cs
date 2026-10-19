using System;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Item
{
    [Serializable]
    public class ItemSpawnDefinition
    {
        public string itemName;
        public ItemRarity rarity;
        public NetworkObject prefab;

        [Min(0)]
        public int spawnWeight = 10;

        [Min(1)]
        public int maxActive = 2;
    }
}