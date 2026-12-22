using System;
using System.Collections;
using TrollArena.Shared.Combat;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public enum ForcedMovementPhase : byte
    {
        Normal = 0,
        Slipping = 1,
        Falling = 2,
        GettingUp = 3,
        Knockback = 4
    }
    public class NetworkPlayerState : NetworkBehaviour
    {
        public string GetReconnectFingerprint()
        {
            var health = GetComponent<NetworkPlayerHealth>();
            var stamina = GetComponent<NetworkPlayerStamina>();
            var inventory = GetComponent<TrollArena.Shared.Item.NetworkPlayerInventory>();
            if (!IsSpawned || health == null || stamina == null || inventory == null ||
                !health.IsSpawned || !stamina.IsSpawned || !inventory.IsSpawned) return null;
            var values = new System.Text.StringBuilder();
            AppendReconnectValue(values, PlayerId.Value);
            AppendReconnectValue(values, IsAlive.Value);
            AppendReconnectValue(values, inventory.SlotQItem.Value);
            AppendReconnectValue(values, inventory.SlotEItem.Value);
            AppendReconnectValue(values, inventory.EquippedSlot.Value);
            AppendReconnectValue(values, inventory.SlotQIceAmmo.Value);
            AppendReconnectValue(values, inventory.SlotEIceAmmo.Value);
            using var hash = System.Security.Cryptography.SHA256.Create();
            return System.Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(values.ToString())));
        }
        private static void AppendReconnectValue(System.Text.StringBuilder values, object value)
        {
            string text = value is float single ? single.ToString("R", System.Globalization.CultureInfo.InvariantCulture) :
                value is double number ? number.ToString("R", System.Globalization.CultureInfo.InvariantCulture) :
                System.Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "";
            values.Append(text.Length).Append(':').Append(text).Append(';');
        }
        public NetworkVariable<FixedString64Bytes> PlayerId = new NetworkVariable<FixedString64Bytes>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public NetworkVariable<FixedString64Bytes> SkinId = new(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public NetworkVariable<bool> IsAlive = new NetworkVariable<bool>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public NetworkVariable<float> MovementSpeedMultiplier =
    new(
        1f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

        public NetworkVariable<bool> IsSlowed =
            new(
                false,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );
        public readonly NetworkVariable<double> SlowEndTime = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        public readonly NetworkVariable<float> SlowDuration = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public NetworkVariable<bool> IsStunned =
    new(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );
        public readonly NetworkVariable<double> StunEndTime = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public readonly NetworkVariable<float> StunDuration = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public NetworkVariable<ForcedMovementPhase> MovementPhase = new(
            ForcedMovementPhase.Normal,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public readonly NetworkVariable<double> ForcedMovementEndTime = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        public readonly NetworkVariable<float> ForcedMovementDuration = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public NetworkVariable<bool> IsThunderShocked = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public readonly NetworkVariable<double> ThunderEndTime = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        public readonly NetworkVariable<float> ThunderDuration = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public NetworkVariable<bool> IsThunderElectroActive = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public NetworkVariable<bool> IsUsingMagnet = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public readonly NetworkVariable<double> MagnetEndTime = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        public readonly NetworkVariable<float> MagnetDuration = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public NetworkVariable<bool> IsShieldActive = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public NetworkVariable<bool> IsSpeedUpActive = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public readonly NetworkVariable<double> SpeedUpEndTime = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public readonly NetworkVariable<float> SpeedUpDuration = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        public readonly NetworkVariable<double> ShieldEndTime = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        public readonly NetworkVariable<float> ShieldDuration = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );
        private Coroutine thunderShockCoroutine;

        public bool IsInForcedMovement => MovementPhase.Value != ForcedMovementPhase.Normal;
        public bool IsActionDisabled => IsStunned.Value || IsThunderShocked.Value;
        private Coroutine slowCoroutine;
        private Coroutine stunCoroutine;
        [Header("Speed Up")]
        private Coroutine speedUpCoroutine;
        private float speedUpMultiplier = 1f;
        private float slowMultiplier = 1f;
        [Header("Shield")]
        private Coroutine shieldCoroutine;

        public static event Action<NetworkPlayerState> HealEffectReceived;
        public void ServerSetMovementPhase(ForcedMovementPhase phase)
        {
            if (!IsServer) return;
            MovementPhase.Value = phase;
        }
        public void ServerApplySlow(
            float speedMultiplier,
            float duration)
        {
            if (!IsServer)
                return;

            if (slowCoroutine != null)
                StopCoroutine(slowCoroutine);

            slowCoroutine = StartCoroutine(
                SlowRoutine(speedMultiplier, duration)
            );
        }

        private IEnumerator SlowRoutine(
            float speedMultiplier,
            float duration)
        {
            slowMultiplier = Mathf.Clamp01(speedMultiplier);
            IsSlowed.Value = true;
            SlowDuration.Value = duration;
            SlowEndTime.Value = NetworkManager.ServerTime.Time + duration;
            ServerRefreshMovementSpeed();
            yield return new WaitForSeconds(duration);
            slowMultiplier = 1f;
            IsSlowed.Value = false;
            SlowEndTime.Value = 0;
            ServerRefreshMovementSpeed();
            NetworkCombatAudio audio = GetComponent<NetworkCombatAudio>();
            audio?.ServerPlaySound(CombatSoundType.IceGunBreak, transform.position);
            slowCoroutine = null;
        }

        public void ServerApplyStun(float duration)
        {
            if (!IsServer) return;
            if (thunderShockCoroutine != null)
            {
                StopCoroutine(thunderShockCoroutine);
                thunderShockCoroutine = null;
                
            }
            IsThunderShocked.Value = false;
            IsThunderElectroActive.Value = false;
            ThunderEndTime.Value = 0;
            ThunderDuration.Value = 0;
            if (stunCoroutine != null)
                StopCoroutine(stunCoroutine);

            stunCoroutine = StartCoroutine(
                StunRoutine(duration)
            );
        }

        private IEnumerator StunRoutine(float duration)
        {
            IsStunned.Value = true;
            StunDuration.Value = duration;
            StunEndTime.Value = NetworkManager.ServerTime.Time + duration;
            yield return new WaitForSeconds(duration);
            StunEndTime.Value = 0;
            IsStunned.Value = false;
            stunCoroutine = null;

        }

        public void ServerClearTemporaryEffects()
        {
            if (!IsServer) return;
            if (slowCoroutine != null)
            {
                StopCoroutine(slowCoroutine);
                slowCoroutine = null;
            }
            if (stunCoroutine != null)
            {
                StopCoroutine(stunCoroutine);
                stunCoroutine = null;
            }
            if (thunderShockCoroutine != null)
            {
                StopCoroutine(thunderShockCoroutine);
                thunderShockCoroutine = null;
            }
            if (speedUpCoroutine != null)
            {
                StopCoroutine(speedUpCoroutine);
                speedUpCoroutine = null;
            }
            if(shieldCoroutine != null)
            {
                StopCoroutine(shieldCoroutine);
                shieldCoroutine = null;
            }

            speedUpMultiplier = 1f;
            slowMultiplier = 1f;
            IsSpeedUpActive.Value = false;
            SpeedUpEndTime.Value = 0;
            SpeedUpDuration.Value = 0;

            IsShieldActive.Value = false;
            ShieldEndTime.Value = 0;
            ShieldDuration.Value = 0;
            ServerRefreshMovementSpeed();
            IsThunderShocked.Value = false;
            IsThunderElectroActive.Value = false;
            MovementSpeedMultiplier.Value = 1f;
            IsSlowed.Value = false;
            IsStunned.Value = false;
            IsShieldActive.Value = false;
            IsSpeedUpActive.Value = false;
            SlowEndTime.Value = 0;
            SlowDuration.Value = 0;
            StunEndTime.Value = 0;
            StunDuration.Value = 0;
            ThunderEndTime.Value = 0;
            ThunderDuration.Value = 0;
        }
        public void ServerApplyThunderShock(float duration, float electroDelay)
        {
            if (!IsServer || !IsSpawned || !IsAlive.Value)
                return;

            if (thunderShockCoroutine != null)
            {
                StopCoroutine(thunderShockCoroutine);
                thunderShockCoroutine = null;
            }

            if (stunCoroutine != null)
            {
                StopCoroutine(stunCoroutine);
                stunCoroutine = null;
                
            }
            IsStunned.Value = false;
            StunEndTime.Value = 0;
            StunDuration.Value = 0;
            thunderShockCoroutine = StartCoroutine(
                ThunderShockRoutine(duration, electroDelay)
            );
        }
        private IEnumerator ThunderShockRoutine(
            float duration,
            float electroDelay)
        {
            IsThunderShocked.Value = true;
            ThunderDuration.Value = duration;
            ThunderEndTime.Value = NetworkManager.ServerTime.Time + duration;
            IsThunderElectroActive.Value = false;

            float delay = Mathf.Clamp(electroDelay, 0f, duration);

            yield return new WaitForSeconds(delay);

            IsThunderElectroActive.Value = true;

            yield return new WaitForSeconds(duration - delay);
            ThunderEndTime.Value = 0;
            ThunderDuration.Value = 0;
            IsThunderElectroActive.Value = false;
            IsThunderShocked.Value = false;

            thunderShockCoroutine = null;
        }
        public bool ServerApplySpeedUp(float multiplier, float duration)
        {
            if (!IsServer || !IsSpawned || !IsAlive.Value)
                return false;

            if (multiplier <= 1f || duration <= 0f)
                return false;

            if (speedUpCoroutine != null)
            {
                StopCoroutine(speedUpCoroutine);
                speedUpCoroutine = null;
            }

            speedUpCoroutine = StartCoroutine(
                SpeedUpRoutine(multiplier, duration)
            );

            return true;
        }

        private IEnumerator SpeedUpRoutine(float multiplier, float duration)
        {
            IsSpeedUpActive.Value = true;
            SpeedUpDuration.Value = duration;
            SpeedUpEndTime.Value = NetworkManager.ServerTime.Time + duration;
            speedUpMultiplier = multiplier;
            ServerRefreshMovementSpeed();

            yield return new WaitForSeconds(duration);

            speedUpMultiplier = 1f;
            ServerRefreshMovementSpeed();
            IsSpeedUpActive.Value = false;
            SpeedUpEndTime.Value = 0;
            speedUpCoroutine = null;
        }

        private void ServerRefreshMovementSpeed()
        {
            if (!IsServer)
                return;

            MovementSpeedMultiplier.Value = slowMultiplier * speedUpMultiplier;
        }

        public bool ServerActiveShield(float duration)
        {
            if (!IsServer || !IsSpawned || !IsAlive.Value) return false;
            if (duration <= 0) return false;
            if(shieldCoroutine != null)
            {
                StopCoroutine(shieldCoroutine);
                shieldCoroutine = null;
            }
            shieldCoroutine = StartCoroutine(ShieldRoutine(duration));
            return true;
        }

        private IEnumerator ShieldRoutine(float duration)
        {
            IsShieldActive.Value = true;
            ShieldDuration.Value = duration;
            ShieldEndTime.Value = NetworkManager.ServerTime.Time + duration;
            yield return new WaitForSeconds(duration);

            IsShieldActive.Value = false;
            ShieldEndTime.Value = 0;
            shieldCoroutine = null;
        }
        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        public void PlayHealEffectRpc()
        {
            HealEffectReceived?.Invoke(this);
        }
        public void ServerSetForcedMovementTimer(float duration)
        {
            if (!IsServer)
                return;

            duration = Mathf.Max(0f, duration);

            ForcedMovementDuration.Value = duration;
            ForcedMovementEndTime.Value =
                NetworkManager.ServerTime.Time + duration;
        }

        public void ServerClearForcedMovementTimer()
        {
            if (!IsServer)
                return;

            ForcedMovementEndTime.Value = 0;
            ForcedMovementDuration.Value = 0;
        }
    }
}
