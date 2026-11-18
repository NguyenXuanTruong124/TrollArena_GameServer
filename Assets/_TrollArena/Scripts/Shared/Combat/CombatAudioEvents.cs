using System;
using UnityEngine;

namespace TrollArena.Shared.Combat
{
    public static class CombatAudioEvents
    {
        public static event Action<Vector3> GunFire;
        public static event Action<Vector3> IceGunFreeze;
        public static event Action<Vector3> IceGunBreak;
        public static event Action<Vector3> PlayerDeath;
        public static event Action<Vector3> MagnetActivate;
        public static event Action<Vector3> ThunderStrike;
        public static event Action<Vector3> TrapPlace;
        public static event Action<Vector3> BananaPlace;
        public static event Action<Vector3> GlovePunch;
        public static event Action<Vector3> BananaSlip;
        public static event Action<Vector3> PlayerFall;
        public static event Action<Vector3> SpeedUpPickup;
        public static event Action<Vector3> PlayerScream;
        public static event Action<Vector3> BombThrow;
        public static event Action<Vector3> TrapTriggered;
        public static event Action<Vector3> HealPickup;
        public static event Action<Vector3> ShieldActivate;
        public static event Action<Vector3> ShieldImpact62;
        public static event Action<Vector3> ShieldImpact64;
        public static event Action<Vector3> GloveMiss;
        public static event Action<Vector3> GloveHitScream;
        public static event Action<Vector3> GloveMissLaugh;

        public static void RaiseMagnetActivate(Vector3 position)
            => MagnetActivate?.Invoke(position);

        public static void RaiseThunderStrike(Vector3 position)
            => ThunderStrike?.Invoke(position);

        public static void RaiseTrapPlace(Vector3 position)
            => TrapPlace?.Invoke(position);

        public static void RaiseBananaPlace(Vector3 position)
            => BananaPlace?.Invoke(position);

        public static void RaiseGlovePunch(Vector3 position)
            => GlovePunch?.Invoke(position);

        public static void RaiseBananaSlip(Vector3 position)
            => BananaSlip?.Invoke(position);

        public static void RaisePlayerFall(Vector3 position)
            => PlayerFall?.Invoke(position);
        public static void RaiseGunFire(Vector3 position)
        {
            GunFire?.Invoke(position);
        }
        public static void RaisePlayerDeath(Vector3 position)
        {
            PlayerDeath?.Invoke(position);
        }
        public static void RaiseSpeedUpPickup(Vector3 position)
        {
            SpeedUpPickup?.Invoke(position);
        }
        public static void RaiseIceGunFreeze(Vector3 position)
        {
            IceGunFreeze?.Invoke(position);
        }

        public static void RaiseIceGunBreak(Vector3 position)
        {
            IceGunBreak?.Invoke(position);
        }
        public static void RaisePlayerScream(Vector3 position)
        {
            PlayerScream?.Invoke(position);
        }
        public static void RaiseBombThrow(Vector3 position)
        {
            BombThrow?.Invoke(position);
        }
        public static void RaiseTrapTriggered(Vector3 position)
        {
            TrapTriggered?.Invoke(position);
        }
        public static void RaiseHealPickup(Vector3 position)
            => HealPickup?.Invoke(position);

        public static void RaiseShieldActivate(Vector3 position)
            => ShieldActivate?.Invoke(position);

        public static void RaiseShieldImpact62(Vector3 position)
            => ShieldImpact62?.Invoke(position);

        public static void RaiseShieldImpact64(Vector3 position)
            => ShieldImpact64?.Invoke(position);
        public static void RaiseGloveMiss(Vector3 position)
            => GloveMiss?.Invoke(position);

        public static void RaiseGloveHitScream(Vector3 position)
            => GloveHitScream?.Invoke(position);

        public static void RaiseGloveMissLaugh(Vector3 position)
            => GloveMissLaugh?.Invoke(position);
    }
}