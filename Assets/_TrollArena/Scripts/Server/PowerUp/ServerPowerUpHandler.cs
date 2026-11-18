using TrollArena.Shared.Combat;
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
                    bool applied = player.ServerApplySpeedUp(definition.value, definition.duration);
                    if (!applied) return false;
                    NetworkCombatAudio networkCombatAudio = player.GetComponent<NetworkCombatAudio>();
                    if (networkCombatAudio != null)
                    {
                        networkCombatAudio.ServerPlaySound(CombatSoundType.SpeedUpPickup, player.transform.position);
                    }
                    else
                    {
                        Debug.LogWarning(
                            "[SPEED AUDIO] Player missing NetworkCombatAudio!"
                        );
                    }
                    return true;

                case PowerUpType.Heal:
                    NetworkPlayerHealth playerHealth = player.GetComponent<NetworkPlayerHealth>();
                    if (playerHealth == null) return false;
                    bool healed = playerHealth.ServerHealth((int)definition.value);
                    if (!healed) return false;
                    player.PlayHealEffectRpc();
                    NetworkCombatAudio networkCombatAudio1 = player.GetComponent<NetworkCombatAudio>();
                    networkCombatAudio1?.ServerPlaySound(CombatSoundType.HealPickup, player.transform.position);
                    return true;

                case PowerUpType.Shield:
                    bool activated = player.ServerActiveShield(definition.duration);
                    if (!activated) return false;
                    NetworkCombatAudio networkCombatAudio2 = player.GetComponent<NetworkCombatAudio>();
                    networkCombatAudio2?.ServerPlaySound(CombatSoundType.ShieldActivate, player.transform.position);
                    return true;

                default:
                    return false;
            }
        }
    }
}