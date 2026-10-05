using Unity.Netcode;

namespace TrollArena.Shared.Gift
{
    public class NetworkScoringGift : NetworkBehaviour
    {
        public NetworkVariable<int> GiftInstanceId = new NetworkVariable<int>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<ScoringGiftType> GiftType = new NetworkVariable<ScoringGiftType>(ScoringGiftType.NONE, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<int> Weight = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    }
}
