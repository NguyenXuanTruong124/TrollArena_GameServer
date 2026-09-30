using Unity.Netcode.Components;

namespace TrollArena.Shared.Player
{
    public class RemoteNetworkTransform : NetworkTransform
    {
        protected override bool OnIsServerAuthoritative()
        {
            return true;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (IsOwner)
            {
                enabled = false;
            }
        }
    }
}