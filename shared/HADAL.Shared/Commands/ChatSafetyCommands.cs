using ProtoBuf;

namespace HADAL.Shared.Commands
{
    /// <summary>
    /// Blocks or unblocks another player (docs/25 §safety): their chat lines stop reaching the blocker, and neither can
    /// send the other private lines or mail while the block stands.
    /// </summary>
    [ProtoContract]
    public sealed class BlockPlayerCommand : ICommand
    {
        [ProtoMember(1)] public string CommandId { get; set; } = string.Empty;
        [ProtoMember(2)] public ulong ClientSequence { get; set; }
        [ProtoMember(3)] public string PlayerId { get; set; } = string.Empty;

        /// <summary>True blocks, false lifts the block.</summary>
        [ProtoMember(4)] public bool Block { get; set; }
    }

    /// <summary>
    /// Reports a chat line, or a player (name, profile, mail) when <see cref="MessageId"/> is 0, to the operators
    /// (docs/25 §safety). The server keeps a copy of the line, so the report outlives the chat history.
    /// </summary>
    [ProtoContract]
    public sealed class ReportPlayerCommand : ICommand
    {
        [ProtoMember(1)] public string CommandId { get; set; } = string.Empty;
        [ProtoMember(2)] public ulong ClientSequence { get; set; }
        [ProtoMember(3)] public string PlayerId { get; set; } = string.Empty;

        /// <summary>The reported line; 0 reports the player.</summary>
        [ProtoMember(4)] public long MessageId { get; set; }

        /// <summary><c>ReportReason</c> value.</summary>
        [ProtoMember(5)] public int Reason { get; set; }
    }
}
