using System;
using UnityEngine;

namespace TrollArena.Shared.Network
{
    [Serializable]
    public class ConnectionPayload
    {
        public string userId;
        public string accessToken;
        public string playerId;
        public string avatarId;
        public string clientVersion;
        public string protocolVersion;
        public string roomId;
        public string matchSessionId;
        public bool automaticReconnect;
    }
}
