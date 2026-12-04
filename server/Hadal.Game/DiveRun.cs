using HADAL.Shared.Enums;

namespace Hadal.Game
{
    /// <summary>A sonar dive (docs/43): where the submarine is, its hull and pings, what it carries.</summary>
    public sealed class DiveRun
    {
        public bool Active { get; set; }
        public int Chapter { get; set; }
        public int Seed { get; set; }

        /// <summary>The contact the submarine is on (<c>SonarChart.NodeId</c>; 0 = start).</summary>
        public int Node { get; set; }

        public int Hull { get; set; }
        public int Pings { get; set; }
        public HashSet<int> Revealed { get; } = new();

        /// <summary>Waiting for the encounter or wreck choice at <see cref="Node"/>.</summary>
        public bool Pending { get; set; }

        public Dictionary<ResourceType, long> Cargo { get; } = new();
        public bool Rewarded { get; set; }
        public string EndReason { get; set; } = string.Empty;
        public int Step { get; set; }
    }
}
