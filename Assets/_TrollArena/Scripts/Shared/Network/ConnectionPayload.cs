using System;
using UnityEngine;

namespace TrollArena.Shared.Network
{
    [Serializable]
    public class ConnectionPayload
    {
        public string playerId;
        public string avatarId;
        public string clientVersion;
        public string protocolVersion;
    }
}
