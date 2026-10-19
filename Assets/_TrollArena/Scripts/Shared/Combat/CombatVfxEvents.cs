using System;
using UnityEngine;

namespace TrollArena.Shared.Combat
{
    public static class CombatVfxEvents
    {
        public static event Action<Vector3> BombExploded;
        public static event Action<Vector3> PlayerHit;

        public static void RaiseBombExplosion(Vector3 position)
        {
            BombExploded?.Invoke(position);
        }

        public static void RaisePlayerHit(Vector3 position)
        {
            PlayerHit?.Invoke(position);
        }
    }
}