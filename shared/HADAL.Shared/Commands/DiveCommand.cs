using ProtoBuf;

namespace HADAL.Shared.Commands
{
    /// <summary>One step of a sonar dive (docs/43): start a run, move to a contact, ping, answer a choice, surface.</summary>
    [ProtoContract]
    public sealed class DiveCommand : ICommand
    {
        [ProtoMember(1)] public string CommandId { get; set; } = string.Empty;
        [ProtoMember(2)] public ulong ClientSequence { get; set; }

        /// <summary>One of <see cref="DiveActions"/>.</summary>
        [ProtoMember(3)] public string Action { get; set; } = string.Empty;

        /// <summary>Start: the chapter (0 = the descent).</summary>
        [ProtoMember(4)] public int Chapter { get; set; }

        /// <summary>Move and ping: the contact's id (<c>SonarChart.NodeId</c>).</summary>
        [ProtoMember(5)] public int Node { get; set; }

        /// <summary>Choose: one of <see cref="DiveChoices"/>.</summary>
        [ProtoMember(6)] public string Choice { get; set; } = string.Empty;
    }

    public static class DiveActions
    {
        public const string Start = "start";
        public const string Move = "move";
        public const string Ping = "ping";
        public const string Choose = "choose";
        public const string Surface = "surface";
        public const string View = "view";

        /// <summary>Choose the submarine's refit at the Dock: <see cref="DiveCommand.Node"/> is the <c>SubmarineRefit</c>.</summary>
        public const string Refit = "refit";
    }

    public static class DiveChoices
    {
        public const string Scan = "scan";
        public const string Observe = "observe";
        public const string Avoid = "avoid";
        public const string Quick = "quick";
        public const string Deep = "deep";
    }
}
