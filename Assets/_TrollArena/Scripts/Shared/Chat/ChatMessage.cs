using Unity.Collections;
using Unity.Netcode;

namespace TrollArena.Shared.Chat
{
    public struct ChatMessage : INetworkSerializable
    {
        public ulong SenderClientId;
        public FixedString128Bytes SenderName;
        public ChatChannel Channel;
        public FixedString512Bytes Content;
        public double ServerTimestamp;
        public FixedString64Bytes MatchSessionId;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref SenderClientId);
            serializer.SerializeValue(ref SenderName);
            serializer.SerializeValue(ref Channel);
            serializer.SerializeValue(ref Content);
            serializer.SerializeValue(ref ServerTimestamp);
            serializer.SerializeValue(ref MatchSessionId);
        }
    }
}