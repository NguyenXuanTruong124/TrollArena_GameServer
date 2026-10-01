using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Item
{
    [RequireComponent(typeof(NetworkObject))]
    public class NetworkWorldItem : NetworkBehaviour
    {
        [SerializeField]
        private ItemType itemType;

        public ItemType ItemType => itemType;
    }
}