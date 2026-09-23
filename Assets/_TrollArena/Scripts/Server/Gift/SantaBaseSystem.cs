using System.Collections.Generic;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class SantaBaseSystem : MonoBehaviour
    {
        [SerializeField] List<SantaBase> santaBaseList = new();

        public bool TryFindBase(Vector3 position, out SantaBase santaBase)
        {
            santaBase = null;
            foreach(SantaBase santa in santaBaseList)
            {
                if (santa == null) continue;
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
