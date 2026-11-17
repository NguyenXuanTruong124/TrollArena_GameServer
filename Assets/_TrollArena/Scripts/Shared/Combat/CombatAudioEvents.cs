using System;
using UnityEngine;

namespace TrollArena.Shared.Combat
{
    public static class CombatAudioEvents
    {
        public static event Action<Vector3> GunFire;
        public static event Action<Vector3> PlayerDeath;
        public static event Action<Vector3> MagnetActivate;
        public static event Action<Vector3> ThunderStrike;
        public static event Action<Vector3> TrapPlace;
        public static event Action<Vector3> BananaPlace;
        public static event Action<Vector3> GlovePunch;
        public static event Action<Vector3> BananaSlip;
        public static event Action<Vector3> PlayerFall;
        public static event Action<Vector3> SpeedUpPickup;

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
    }
}