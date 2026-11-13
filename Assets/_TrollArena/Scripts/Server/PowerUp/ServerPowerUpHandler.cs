using TrollArena.Shared.Item;
using TrollArena.Shared.Player;
using UnityEngine;

namespace TrollArena.Server.Item
{
    public class ServerPowerUpHandler : MonoBehaviour
    {
        private void OnEnable()
        {
            NetworkAutoPickup.ServerPickupRequested += HandlePickup;
        }

        private void OnDisable()
        {
            NetworkAutoPickup.ServerPickupRequested -= HandlePickup;
        }

        private bool HandlePickup(
            NetworkAutoPickup pickup,
            NetworkPlayerState player)
        {
            if (pickup == null || player == null)
                return false;

            PowerUpDefinition definition = pickup.Definition;

            if (definition == null)
                return false;

            switch (definition.type)
            {
                case PowerUpType.SpeedUp:
                    return player.ServerApplySpeedUp(
                        definition.value,
                        definition.duration
                    );

                case PowerUpType.Heal:
                    NetworkPlayerHealth playerHealth = player.GetComponent<NetworkPlayerHealth>();
                    if (playerHealth == null) return false;
                    bool healed = playerHealth.ServerHealth((int)definition.value);
                    if (!healed) return false;
                    player.PlayHealEffectRpc();
                    return true;

                case PowerUpType.Shield:
                    return player.ServerActiveShield(
                        definition.duration
                    );

                default:
                    return false;
            }
        }
    }
}