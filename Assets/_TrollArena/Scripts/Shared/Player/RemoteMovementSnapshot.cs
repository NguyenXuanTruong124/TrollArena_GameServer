using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public struct RemoteMovementSnapshot : INetworkSerializable
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public double ServerTime;

        public RemoteMovementSnapshot(
            Vector3 position,
            Quaternion rotation,
            double serverTime)
        {
            Position = position;
            Rotation = rotation;
            ServerTime = serverTime;
        }

        public void NetworkSerialize<T>(
            BufferSerializer<T> serializer)
            where T : IReaderWriter
        {
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref Rotation);
            serializer.SerializeValue(ref ServerTime);
        }
    }
}