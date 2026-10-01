using Unity.Netcode;

namespace TrollArena.Shared.Item
{
    public class NetworkPlayerInventory : NetworkBehaviour
    {
        public NetworkVariable<ItemType> EquippedItem =
            new(
                ItemType.None,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );

        public bool ServerTryAddItem(ItemType itemType)
        {
            if (!IsServer)
                return false;

            if (itemType == ItemType.None)
                return false;

            if (EquippedItem.Value != ItemType.None)
                return false;

            EquippedItem.Value = itemType;

            return true;
        }

        public bool ServerTryConsumeItem(ItemType expectedItem)
        {
            if (!IsServer)
                return false;

            if (EquippedItem.Value != expectedItem)
                return false;

            EquippedItem.Value = ItemType.None;

            return true;
        }

        public bool ServerHasItem(ItemType itemType)
        {
            if (!IsServer)
                return false;

            return EquippedItem.Value == itemType;
        }
    }
}