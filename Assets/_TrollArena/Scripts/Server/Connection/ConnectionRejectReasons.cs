using UnityEngine;

public static class ConnectionRejectReasons
{
    public const string EmptyPayload = "EMPTY_CONNECTION_PAYLOAD";

    public const string InvalidPayload = "INVALID_CONNECTION_PAYLOAD";

    public const string InvalidPlayerId = "INVALID_PLAYER_ID";

    public const string ProtocolMismatch = "PROTOCOL_VERSION_MISMATCH";
}
