using System;
using UnityEngine;

namespace TrollArena.Shared.Combat
{
    public static class CombatVfxEvents
    {
        public static event Action<Vector3> BombExploded;
        public static event Action<Vector3> PlayerHit;
        public static event Action<ulong> BananaSlipped;
        public static event Action<ulong, Vector3> GloveHit;

        public static void RaiseBombExplosion(Vector3 position)
        {
            BombExploded?.Invoke(position);
        }

        public static void RaisePlayerHit(Vector3 position)
        {
            PlayerHit?.Invoke(position);
        }
        public static void RaiseBananaSlip(ulong playerNetworkObjectId)
        {
            BananaSlipped?.Invoke(playerNetworkObjectId);
        }
        public static void RaiseGloveHit(
            ulong targetNetworkObjectId,
            Vector3 impactPosition)
        {
            GloveHit?.Invoke(targetNetworkObjectId, impactPosition);
        }
    }
}