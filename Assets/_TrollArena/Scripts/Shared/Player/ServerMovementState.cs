using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class ServerMovementState : INetworkSerializable
    {
        private Vector3 position;
        public Vector3 Position => position;
        private Quaternion rotation;
        public Quaternion Rotation => rotation;
        private uint lastProcessedInputSequence;
        public uint LastProcessedInputSequence => lastProcessedInputSequence;
        private float verticalVelocity;
        public float VerticalVelocity => verticalVelocity;

        public ServerMovementState() { }

        public ServerMovementState(Vector3 position, Quaternion rotation, uint lastProcessedInputSequence, float verticalVelocity)
        {
            this.position = position;
            this.rotation = rotation;
            this.lastProcessedInputSequence = lastProcessedInputSequence;
            this.verticalVelocity = verticalVelocity;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref position);
            serializer.SerializeValue(ref rotation);
            serializer.SerializeValue(ref lastProcessedInputSequence);
            serializer.SerializeValue(ref verticalVelocity);
        }
    }
}
