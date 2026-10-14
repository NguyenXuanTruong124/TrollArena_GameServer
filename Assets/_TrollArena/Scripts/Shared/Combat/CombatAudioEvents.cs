using System;
using UnityEngine;

namespace TrollArena.Shared.Combat
{
    public static class CombatAudioEvents
    {
        public static event Action<Vector3> GunFire;
        public static event Action<Vector3> PlayerDeath;

        public static void RaiseGunFire(Vector3 position)
        {
            GunFire?.Invoke(position);
        }

        public static void RaisePlayerDeath(Vector3 position)
        {
            PlayerDeath?.Invoke(position);
        }
    }
}