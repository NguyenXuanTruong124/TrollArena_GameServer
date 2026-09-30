using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class MovementInputCommand : INetworkSerializable
    {
        private uint sequence;
        public uint Sequence => sequence;
        private Vector2 input;
        public Vector2 Input => input;
        private float deltaTime;
        public float DeltaTime => deltaTime;

        public MovementInputCommand(uint sequence, Vector2 input, float deltaTime)
        {
            this.sequence = sequence;
            this.input = input;
            this.deltaTime = deltaTime;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref sequence);
            serializer.SerializeValue(ref input);
            serializer.SerializeValue(ref deltaTime);
        }
    }

}
