using UnityEngine;

namespace TrollArena.Shared.Item
{
    [CreateAssetMenu(
        fileName = "PowerUpDefinition",
        menuName = "TrollArena/PowerUp Definition"
    )]
    public class PowerUpDefinition : ScriptableObject
    {
        public PowerUpType type;

        [Header("Effect")]
        public float value = 1.5f;
        public float duration = 5f;
    }
}