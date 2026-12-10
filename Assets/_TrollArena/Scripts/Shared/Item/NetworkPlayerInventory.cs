using Unity.Netcode;

namespace TrollArena.Shared.Item
{
    public class NetworkPlayerInventory : NetworkBehaviour
    {
        public readonly struct ServerItemAction
        {
            internal readonly uint Id;
            internal readonly int Slot;
            internal readonly ItemType Item;
            internal readonly uint SlotRevision;
            internal readonly int IceAmmo;

            internal ServerItemAction(uint id, int slot, ItemType item, uint slotRevision, int iceAmmo)
            {
                Id = id;
                Slot = slot;
                Item = item;
                SlotRevision = slotRevision;
                IceAmmo = iceAmmo;
            }
        }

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
        private uint nextActionId;
        private uint activeActionId;
        private uint slotQRevision;
        private uint slotERevision;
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
                slotQRevision++;
                return true;
            }

            if (SlotEItem.Value == ItemType.None)
            {
                SlotEItem.Value = itemType;
                SlotEIceAmmo.Value = itemType == ItemType.IceGun ? IceGunMaxAmmo : 0;
                slotERevision++;
                return true;
            }
            return false;
        }

        public bool ServerTryEquipSlot(int slot)
        {
            if (!IsServer)
                return false;

            if (activeActionId != 0)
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

            if (activeActionId != 0)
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
                    SlotQIceAmmo.Value = 0;
                    slotQRevision++;
                    break;

                case SlotE:
                    SlotEItem.Value = ItemType.None;
                    SlotEIceAmmo.Value = 0;
                    slotERevision++;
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

        public bool ServerTryBeginEquippedAction(ItemType expectedItem, out ServerItemAction action)
        {
            action = default;
            if (!IsServer || activeActionId != 0 || expectedItem == ItemType.None)
                return false;

            int slot = EquippedSlot.Value;
            if ((slot != SlotQ && slot != SlotE) || GetItemInSlot(slot) != expectedItem)
                return false;
            if (expectedItem == ItemType.IceGun && GetIceAmmo(slot) <= 0)
                return false;

            uint id = ++nextActionId;
            if (id == 0) id = ++nextActionId;
            activeActionId = id;
            action = new ServerItemAction(id, slot, expectedItem, GetSlotRevision(slot), GetIceAmmo(slot));
            return true;
        }

        public bool ServerCanCommitAction(ServerItemAction action)
        {
            return IsServer && action.Id != 0 && activeActionId == action.Id
                && EquippedSlot.Value == action.Slot
                && GetItemInSlot(action.Slot) == action.Item
                && GetSlotRevision(action.Slot) == action.SlotRevision
                && (action.Item != ItemType.IceGun || GetIceAmmo(action.Slot) > 0);
        }

        public bool ServerTryCommitAction(ServerItemAction action)
        {
            if (!ServerCanCommitAction(action)) return false;
            try
            {
                if (action.Item == ItemType.IceGun)
                {
                    NetworkVariable<int> ammo = GetIceAmmoVariable(action.Slot);
                    ammo.Value--;
                    if (ammo.Value > 0)
                    {
                        activeActionId = 0;
                        return true;
                    }
                }

                SetSlotEmpty(action.Slot);
                EquippedSlot.Value = NoSlotEquipped;
                activeActionId = 0;
                return true;
            }
            catch (System.Exception exception)
            {
                bool restored = TryRestoreActionState(action, allowPartialCommit: true);
                activeActionId = 0;
                UnityEngine.Debug.LogError($"[ITEM ACTION] Inventory commit failed | Item={action.Item} | Restored={restored} | {exception}");
                return false;
            }
        }

        public bool ServerTryRestoreCommittedAction(ServerItemAction action)
        {
            if (!IsServer || activeActionId != 0) return false;
            return TryRestoreActionState(action, allowPartialCommit: false);
        }

        private bool TryRestoreActionState(ServerItemAction action, bool allowPartialCommit)
        {
            if (action.Id == 0 || (action.Slot != SlotQ && action.Slot != SlotE)) return false;
            try
            {
                uint revision = GetSlotRevision(action.Slot);
                ItemType item = GetItemInSlot(action.Slot);
                int ammo = GetIceAmmo(action.Slot);
                bool consumedSlot = item == ItemType.None
                    && EquippedSlot.Value == NoSlotEquipped
                    && (revision == unchecked(action.SlotRevision + 1)
                        || (allowPartialCommit && revision == action.SlotRevision));
                if (consumedSlot)
                {
                    SetSlot(action.Slot, action.Item, action.IceAmmo);
                    EquippedSlot.Value = action.Slot;
                    return true;
                }

                bool consumedAmmo = action.Item == ItemType.IceGun
                    && item == ItemType.IceGun && EquippedSlot.Value == action.Slot
                    && revision == action.SlotRevision && ammo == action.IceAmmo - 1;
                if (consumedAmmo)
                {
                    GetIceAmmoVariable(action.Slot).Value = action.IceAmmo;
                    return true;
                }
            }
            catch (System.Exception exception)
            {
                UnityEngine.Debug.LogError($"[ITEM ACTION] Inventory restore failed | Item={action.Item} | {exception}");
            }
            return false;
        }

        public bool ServerTryCancelAction(ServerItemAction action)
        {
            if (!IsServer || action.Id == 0 || activeActionId != action.Id)
                return false;
            activeActionId = 0;
            return true;
        }

        private uint GetSlotRevision(int slot) => slot == SlotQ ? slotQRevision : slotERevision;

        private int GetIceAmmo(int slot) => GetIceAmmoVariable(slot)?.Value ?? 0;

        private NetworkVariable<int> GetIceAmmoVariable(int slot) => slot switch
        {
            SlotQ => SlotQIceAmmo,
            SlotE => SlotEIceAmmo,
            _ => null
        };

        private void SetSlotEmpty(int slot)
        {
            if (slot == SlotQ)
            {
                SlotQItem.Value = ItemType.None;
                SlotQIceAmmo.Value = 0;
                slotQRevision++;
            }
            else
            {
                SlotEItem.Value = ItemType.None;
                SlotEIceAmmo.Value = 0;
                slotERevision++;
            }
        }

        private void SetSlot(int slot, ItemType item, int iceAmmo)
        {
            if (slot == SlotQ)
            {
                SlotQItem.Value = item;
                SlotQIceAmmo.Value = iceAmmo;
                slotQRevision++;
            }
            else
            {
                SlotEItem.Value = item;
                SlotEIceAmmo.Value = iceAmmo;
                slotERevision++;
            }
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void ToggleEquipSlotRpc(int slot, RpcParams rpcParams = default)
        {
            if (!(GetComponent<TrollArena.Shared.Player.NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            ServerTryEquipSlot(slot);
        }

        public bool ServerTryConsumeIceAmmo()
        {
            if (!IsServer)
                return false;

            if (activeActionId != 0)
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
