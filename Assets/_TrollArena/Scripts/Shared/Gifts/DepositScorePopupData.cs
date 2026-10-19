
using System;
using Unity.Netcode;

namespace TrollArena.Shared.Gift
{
    public struct DepositScorePopupData : INetworkSerializable
    {
        public ScoringGiftType GiftType;
        public int Score;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer)
            where T : IReaderWriter
        {
            serializer.SerializeValue(ref GiftType);
            serializer.SerializeValue(ref Score);
        }
    }

    public struct DepositComboPopupData : INetworkSerializable
    {
        public bool HasCombo;
        public int BonusScore;
        public string ComboName;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer)
            where T : IReaderWriter
        {
            serializer.SerializeValue(ref HasCombo);
            serializer.SerializeValue(ref BonusScore);

            Unity.Collections.FixedString128Bytes name = ComboName ?? "";

            serializer.SerializeValue(ref name);

            if (serializer.IsReader)
                ComboName = name.ToString();
        }
    }
}
