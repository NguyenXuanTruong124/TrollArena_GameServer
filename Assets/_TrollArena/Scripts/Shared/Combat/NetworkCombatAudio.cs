using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Combat
{
    public enum CombatSoundType
    {
        MagnetActivate,
        ThunderStrike,
        TrapPlace,
        BananaPlace,
        GlovePunch,
        BananaSlip,
        PlayerFall,
        SpeedUpPickup,
        IceGunFreeze,
        IceGunBreak,
        PlayerScream,
        BombThrow,
        TrapTriggered,
        HealPickup,
        ShieldActivate,
        ShieldImpact62,
        ShieldImpact64,
        GloveMiss,
        GloveHitScream,
        GloveMissLaugh
    }

    public class NetworkCombatAudio : NetworkBehaviour
    {
        public void ServerPlaySound(
            CombatSoundType sound,
            Vector3 position)
        {
            if (!IsServer || !IsSpawned) return;

            PlaySoundRpc(sound, position);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlaySoundRpc(
            CombatSoundType sound,
            Vector3 position)
        {
            switch (sound)
            {
                case CombatSoundType.MagnetActivate:
                    CombatAudioEvents.RaiseMagnetActivate(position);
                    break;

                case CombatSoundType.ThunderStrike:
                    CombatAudioEvents.RaiseThunderStrike(position);
                    break;

                case CombatSoundType.TrapPlace:
                    CombatAudioEvents.RaiseTrapPlace(position);
                    break;

                case CombatSoundType.BananaPlace:
                    CombatAudioEvents.RaiseBananaPlace(position);
                    break;

                case CombatSoundType.GlovePunch:
                    CombatAudioEvents.RaiseGlovePunch(position);
                    break;

                case CombatSoundType.BananaSlip:
                    CombatAudioEvents.RaiseBananaSlip(position);
                    break;

                case CombatSoundType.PlayerFall:
                    CombatAudioEvents.RaisePlayerFall(position);
                    break;
                case CombatSoundType.SpeedUpPickup:
                    CombatAudioEvents.RaiseSpeedUpPickup(position);
                    break;

                case CombatSoundType.IceGunFreeze:
                    CombatAudioEvents.RaiseIceGunFreeze(position);
                    break;

                case CombatSoundType.IceGunBreak:
                    CombatAudioEvents.RaiseIceGunBreak(position);
                    break;
                case CombatSoundType.PlayerScream:
                    CombatAudioEvents.RaisePlayerScream(position);
                    break;
                case CombatSoundType.BombThrow:
                    CombatAudioEvents.RaiseBombThrow(position);
                    break;
                case CombatSoundType.HealPickup:
                    CombatAudioEvents.RaiseHealPickup(position);
                    break;

                case CombatSoundType.ShieldActivate:
                    CombatAudioEvents.RaiseShieldActivate(position);
                    break;

                case CombatSoundType.ShieldImpact62:
                    CombatAudioEvents.RaiseShieldImpact62(position);
                    break;

                case CombatSoundType.ShieldImpact64:
                    CombatAudioEvents.RaiseShieldImpact64(position);
                    break;
                case CombatSoundType.GloveMiss:
                    CombatAudioEvents.RaiseGloveMiss(position);
                    break;

                case CombatSoundType.GloveHitScream:
                    CombatAudioEvents.RaiseGloveHitScream(position);
                    break;

                case CombatSoundType.GloveMissLaugh:
                    CombatAudioEvents.RaiseGloveMissLaugh(position);
                    break;
            }
        }
    }
}