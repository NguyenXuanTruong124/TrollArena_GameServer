
using System.Collections.Generic;
using Unity.Netcode;

namespace TrollArena.Shared.Room
{
    public class RoomStateSnapshot : INetworkSerializable
    {
        private string roomId;
        public string RoomId => roomId;
        private ulong hostClientId;
        public ulong HostClientId => hostClientId;
        private RoomPlayerSnapshot[] players;
        public RoomPlayerSnapshot[] Players => players;

        public RoomStateSnapshot() { }
        public RoomStateSnapshot(string roomId, ulong hostClientId, RoomPlayerSnapshot[] players) 
        { 
            this.roomId = roomId;
            this.hostClientId = hostClientId;
            this.players = players;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref roomId);
            serializer.SerializeValue(ref hostClientId);
            serializer.SerializeValue(ref players);
        }
    }
}
