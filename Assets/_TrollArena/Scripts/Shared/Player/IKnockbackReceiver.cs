using UnityEngine;

namespace TrollArena.Shared.Player
{
    public interface IKnockbackReceiver
    {
        bool ServerApplyKnockback(Vector3 direction);
    }
}