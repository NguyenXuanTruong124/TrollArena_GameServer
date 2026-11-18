
using UnityEngine;

namespace TrollArena.Shared.Item
{
    public class NetworkBananaTrap : NetworkTrap
    {
        [Header("Banana Slip")]
        [SerializeField] private float slipDistance = 10f;
        [SerializeField] private float slipDuration = 0.45f;

        public float SlipDistance => slipDistance;
        public float SlipDuration => slipDuration;
    }
}
