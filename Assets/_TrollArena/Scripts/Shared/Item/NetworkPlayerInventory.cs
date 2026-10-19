using Unity.Netcode;

namespace TrollArena.Shared.Item
{
    public class NetworkPlayerInventory : NetworkBehaviour
    {
        public const int SlotQ = 0;
        public const int SlotE = 1;
        public const int NoSlotEquipped = -1;
        public const int IceGunMaxAmmo = 3;
        public NetworkVariable<ItemType> SlotQItem =
            new(
                ItemType.None,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );

        public NetworkVariable<ItemType> SlotEItem =
            new(
                ItemType.None,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );

        public NetworkVariable<int> EquippedSlot =
            new(
                NoSlotEquipped,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );
        public NetworkVariable<int> SlotQIceAmmo = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        public NetworkVariable<int> SlotEIceAmmo = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public ItemType GetItemInSlot(int slot)
        {
            return slot switch
            {
                SlotQ => SlotQItem.Value,
                SlotE => SlotEItem.Value,
                _ => ItemType.None
            };
        }
        public ItemType GetEquippedItem()
        {
            if (EquippedSlot.Value == NoSlotEquipped)
                return ItemType.None;

            return GetItemInSlot(EquippedSlot.Value);
        }
        public bool ServerTryAddItem(ItemType itemType)
        {
            if (!IsServer)
                return false;

            if (itemType == ItemType.None)
                return false;
            if (SlotQItem.Value == ItemType.None)
            {
                SlotQItem.Value = itemType;
                SlotQIceAmmo.Value = itemType == ItemType.IceGun ? IceGunMaxAmmo : 0;
                return true;
            }

            if (SlotEItem.Value == ItemType.None)
            {
                SlotEItem.Value = itemType;
                SlotEIceAmmo.Value = itemType == ItemType.IceGun ? IceGunMaxAmmo : 0;
                return true;
            }
            return false;
        }

        public bool ServerTryEquipSlot(int slot)
        {
            if (!IsServer)
                return false;

            if (slot != SlotQ && slot != SlotE)
                return false;

            ItemType item = GetItemInSlot(slot);
            if (item == ItemType.None)
                return false;
            if (EquippedSlot.Value == slot)
            {
                EquippedSlot.Value = NoSlotEquipped;
                return true;
            }
            EquippedSlot.Value = slot;
            return true;
        }


        public bool ServerTryConsumeEquippedItem(
            ItemType expectedItem)
        {
            if (!IsServer)
                return false;

            int slot = EquippedSlot.Value;

            if (slot == NoSlotEquipped)
                return false;

            if (GetItemInSlot(slot) != expectedItem)
                return false;

            switch (slot)
            {
                case SlotQ:
                    SlotQItem.Value = ItemType.None;
                    break;

                case SlotE:
                    SlotEItem.Value = ItemType.None;
                    break;

                default:
                    return false;
            }

            EquippedSlot.Value = NoSlotEquipped;

            return true;
        }

        public bool ServerHasEquippedItem(ItemType itemType)
        {
            if (!IsServer)
                return false;

            return GetEquippedItem() == itemType;
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void ToggleEquipSlotRpc(int slot)
        {
            ServerTryEquipSlot(slot);
        }

        public bool ServerTryConsumeIceAmmo()
        {
            if (!IsServer)
                return false;

            int slot = EquippedSlot.Value;

            if (GetItemInSlot(slot) != ItemType.IceGun)
                return false;

            NetworkVariable<int> ammo = slot switch
            {
                SlotQ => SlotQIceAmmo,
                SlotE => SlotEIceAmmo,
                _ => null
            };

            if (ammo == null || ammo.Value <= 0)
                return false;

            ammo.Value--;

            if (ammo.Value == 0)
            {
                ServerTryConsumeEquippedItem(ItemType.IceGun);
            }

            return true;
        }
    }
}