using ProtoBuf;

namespace HADAL.Shared.Commands
{
    /// <summary>
    /// Gateway handshake — schema negotiation and session bootstrap.
    /// </summary>
    [ProtoContract]
    public sealed class ClientAuthCommand : ICommand
    {
        [ProtoMember(1)] public string CommandId { get; set; } = string.Empty;
        [ProtoMember(2)] public ulong ClientSequence { get; set; }
        [ProtoMember(3)] public uint ClientSchemaVersion { get; set; }
        [ProtoMember(4)] public string ClientVersion { get; set; } = string.Empty;
        [ProtoMember(5)] public string DeviceId { get; set; } = string.Empty;

        /// <summary>JWT from the Auth API (schema 3+). The account id in it is the player's identity.</summary>
        [ProtoMember(6)] public string AccessToken { get; set; } = string.Empty;

        /// <summary>
        /// The game language ("tr", "zh-Hans"; empty = unknown). Lets the first event list arrive in one language instead of
        /// all of them before the client sends its notification choices. Older servers ignore it.
        /// </summary>
        [ProtoMember(7)] public string Language { get; set; } = string.Empty;
    }
}
