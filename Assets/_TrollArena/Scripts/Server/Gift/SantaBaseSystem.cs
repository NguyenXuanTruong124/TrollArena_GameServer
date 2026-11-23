using System.Collections.Generic;
using TrollArena.Server.Gameplay;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class SantaBaseSystem : MonoBehaviour
    {
        [SerializeField] List<SantaBase> santaBaseList = new();
        private ServerMapController mapController;

        public bool TryFindBase(Vector3 position, out SantaBase santaBase)
        {
            santaBase = null;
            if (mapController == null)
                mapController = FindFirstObjectByType<ServerMapController>();

            foreach(SantaBase santa in santaBaseList)
            {
                if (santa == null || !santa.gameObject.activeInHierarchy) continue;
                if (mapController != null && mapController.IsMapReady && santa.MapId != mapController.ActiveMapId)
                    continue;
                if (santa.IsInside(position))
                {
                    santaBase = santa;
                    return true;
                }
            }
            return false;
        }
        
    }
}
